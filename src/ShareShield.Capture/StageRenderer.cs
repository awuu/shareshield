using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ShareShield.Core;
using SharpGen.Runtime;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace ShareShield.Capture;

/// <summary>Straight BGRA pixels with premultiplied alpha, 4 bytes each.</summary>
public sealed record Bitmap32(int Width, int Height, byte[] Pixels);

/// <summary>How the stage looks when nothing but the stage itself is drawn.</summary>
public sealed record StageLook(uint BackgroundRgb, uint CurtainRgb, Bitmap32? CurtainText);

/// <summary>Draws the stage on the graphics card: background, window pictures, curtain.</summary>
internal sealed unsafe class StageRenderer : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Quad { public Vector4 Dest, Source; public Vector2 Stage, Extra; public Vector4 Tint; }

    private readonly ID3D11DeviceContext _context;
    private readonly IDXGIFactory2 _factory;
    private readonly ID3D11VertexShader _vertex;
    private readonly ID3D11PixelShader _picture, _curtain;
    private readonly ID3D11Buffer _quad;
    private readonly ID3D11SamplerState _sampler;
    private readonly ID3D11BlendState _blend;

    private IDXGISwapChain1? _swapChain;
    private ID3D11Texture2D? _stage;
    private ID3D11RenderTargetView? _stageTarget;
    private ID3D11ShaderResourceView? _stageView;
    private ID3D11Texture2D? _preview;
    private ID3D11RenderTargetView? _previewTarget;
    private readonly ID3D11Texture2D?[] _previewReads = new ID3D11Texture2D?[2];
    private int _previewIndex;
    private bool _previewPending;
    private ID3D11ShaderResourceView? _text;
    private Bitmap32? _textSource;

    public StageRenderer(bool software)
    {
        IsSoftware = software;
        D3D11.D3D11CreateDevice(null, software ? DriverType.Warp : DriverType.Hardware, DeviceCreationFlags.BgraSupport,
            [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0], out ID3D11Device? device, out ID3D11DeviceContext? context).CheckError();
        Device = device!;
        _context = context!;

        using (var threads = Device.QueryInterface<ID3D11Multithread>()) threads.SetMultithreadProtected(true);
        using (var dxgi = Device.QueryInterface<IDXGIDevice>())
        {
            Marshal.ThrowExceptionForHR(Native.CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out nint abi));
            WinrtDevice = MarshalInterface<IDirect3DDevice>.FromAbi(abi);
            Marshal.Release(abi);
            using var adapter = dxgi.GetAdapter();
            _factory = adapter.GetParent<IDXGIFactory2>();
        }

        string source = ReadShader();
        _vertex = Device.CreateVertexShader(Compile(source, "VsQuad", "vs_5_0"));
        _picture = Device.CreatePixelShader(Compile(source, "PsPicture", "ps_5_0"));
        _curtain = Device.CreatePixelShader(Compile(source, "PsCurtain", "ps_5_0"));
        _quad = Device.CreateBuffer(new BufferDescription((uint)sizeof(Quad), BindFlags.ConstantBuffer));
        _sampler = Device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear,
            TextureAddressMode.Clamp, TextureAddressMode.Clamp, TextureAddressMode.Clamp, 0, 1, ComparisonFunction.Never, 0, float.MaxValue));
        _blend = Device.CreateBlendState(BlendDescription.AlphaBlend);
    }

    public ID3D11Device Device { get; }
    public IDirect3DDevice WinrtDevice { get; }
    public bool IsSoftware { get; }
    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>True when the driver was reset or the card disappeared.</summary>
    public bool IsLost => Device.DeviceRemovedReason.Failure;

    public bool HasNewAdapter => !_factory.IsCurrent;

    public void SetSize(int width, int height)
    {
        if (width == Width && height == Height) return;
        Width = width;
        Height = height;
        _stageView?.Dispose();
        _stageTarget?.Dispose();
        _stage?.Dispose();
        _stage = Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 0,
            BindFlags.RenderTarget | BindFlags.ShaderResource, miscFlags: ResourceOptionFlags.GenerateMips));
        _stageTarget = Device.CreateRenderTargetView(_stage, new RenderTargetViewDescription(RenderTargetViewDimension.Texture2D, Format.B8G8R8A8_UNorm));
        _stageView = Device.CreateShaderResourceView(_stage);
        _swapChain?.ResizeBuffers(2, (uint)width, (uint)height, Format.B8G8R8A8_UNorm, SwapChainFlags.None).CheckError();
    }

    public void AttachWindow(nint hwnd)
    {
        DetachWindow();
        _swapChain = _factory.CreateSwapChainForHwnd(Device, hwnd, new SwapChainDescription1
        {
            Width = (uint)Width, Height = (uint)Height, Format = Format.B8G8R8A8_UNorm, BufferCount = 2,
            BufferUsage = Usage.RenderTargetOutput, SampleDescription = new SampleDescription(1, 0),
            SwapEffect = SwapEffect.FlipDiscard, Scaling = Scaling.Stretch, AlphaMode = AlphaMode.Ignore,
        });
        _factory.MakeWindowAssociation(hwnd, WindowAssociationFlags.IgnoreAll);
    }

    public void DetachWindow()
    {
        if (_swapChain is null) return;
        _swapChain.Dispose();
        _swapChain = null;
        _context.ClearState();
        _context.Flush();
    }

    /// <param name="closed">How far the curtain is closed, from 0 to 1.</param>
    public void Draw(StageFrame frame, IReadOnlyDictionary<WindowKey, WindowCapture> captures, StageLook look, float closed, float textOpacity)
    {
        _context.ClearRenderTargetView(_stageTarget!, Color(look.BackgroundRgb));
        _context.OMSetRenderTargets(_stageTarget!);
        _context.OMSetBlendState(_blend);
        _context.RSSetViewport(0, 0, Width, Height);
        _context.IASetInputLayout(null);
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
        _context.VSSetShader(_vertex);
        _context.PSSetSampler(0, _sampler);
        _context.VSSetConstantBuffer(0, _quad);
        _context.PSSetConstantBuffer(0, _quad);

        var transform = StageTransform.Fit(frame.Canvas, Width, Height, frame.MaxScale);
        foreach (var placement in frame.BottomToTop)
        {
            if (!captures.TryGetValue(placement.Key, out var capture) || capture.View is null) continue;
            var (x, y, w, h) = transform.Apply(placement.Bounds);
            DrawPicture(capture.View, new(x, y, w, h), new(0, 0, capture.UsedPart.Width, capture.UsedPart.Height), 1);
        }

        if (closed > 0) DrawCurtain(look, closed, textOpacity);
        _context.OMSetRenderTargets((ID3D11RenderTargetView?)null!);
    }

    private void DrawCurtain(StageLook look, float closed, float textOpacity)
    {
        var tint = Color(look.CurtainRgb);
        float half = MathF.Ceiling(Width / 2f * closed) + (closed >= 1 ? 1 : 0);
        _context.PSSetShader(_curtain);
        for (int side = 0; side < 2; side++)
        {
            Upload(new Quad
            {
                Dest = new(side == 0 ? 0 : Width - half, 0, half, Height), Source = new(0, 0, 1, 1),
                Stage = new(Width, Height), Extra = new(1, side), Tint = new(tint.R, tint.G, tint.B, 1),
            });
            _context.Draw(4, 0);
        }

        if (textOpacity <= 0 || TextView(look.CurtainText) is not { } text) return;
        float scale = Math.Min(1, Math.Min(Width * 0.8f / look.CurtainText!.Width, Height * 0.5f / look.CurtainText.Height));
        float w = look.CurtainText.Width * scale, h = look.CurtainText.Height * scale;
        DrawPicture(text, new(MathF.Round((Width - w) / 2), MathF.Round((Height - h) / 2), w, h), new(0, 0, 1, 1), textOpacity);
    }

    public void Present()
    {
        if (_swapChain is null) return;
        using (var back = _swapChain.GetBuffer<ID3D11Texture2D>(0))
            _context.CopySubresourceRegion(back, 0, 0, 0, 0, _stage!, 0);
        _swapChain.Present(0, PresentFlags.None).CheckError();
    }

    /// <summary>Queues a small copy of the finished stage. <see cref="ReadPreview"/> collects it on the next frame.</summary>
    public void QueuePreview(int width, int height)
    {
        if (_preview is null || _preview.Description.Width != width || _preview.Description.Height != height)
        {
            DropPreview();
            _preview = Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 1, BindFlags.RenderTarget));
            _previewTarget = Device.CreateRenderTargetView(_preview);
            for (int i = 0; i < _previewReads.Length; i++)
                _previewReads[i] = Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 1,
                    BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        }

        _context.GenerateMips(_stageView!);
        _context.OMSetRenderTargets(_previewTarget!);
        _context.OMSetBlendState(null);
        _context.RSSetViewport(0, 0, width, height);
        _context.PSSetShader(_picture);
        _context.PSSetShaderResource(0, _stageView!);
        Upload(new Quad { Dest = new(0, 0, width, height), Source = new(0, 0, 1, 1), Stage = new(width, height), Extra = new(1, 0) });
        _context.Draw(4, 0);
        _context.PSSetShaderResource(0, null!);
        _context.OMSetRenderTargets((ID3D11RenderTargetView?)null!);
        _previewIndex ^= 1;
        _context.CopyResource(_previewReads[_previewIndex]!, _preview);
        _context.Flush();
        _previewPending = true;
    }

    public Bitmap32? ReadPreview()
    {
        if (!_previewPending || _previewReads[_previewIndex] is not { } texture) return null;
        var result = _context.Map(texture, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.DoNotWait, out var map);
        if (result.Failure) return null;
        int width = (int)texture.Description.Width, height = (int)texture.Description.Height;
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            new ReadOnlySpan<byte>((byte*)map.DataPointer + y * map.RowPitch, width * 4).CopyTo(pixels.AsSpan(y * width * 4));
        _context.Unmap(texture, 0);
        _previewPending = false;
        return new Bitmap32(width, height, pixels);
    }

    public bool IsPreviewPending => _previewPending;

    public void Dispose()
    {
        DetachWindow();
        DropPreview();
        _text?.Dispose();
        _stageView?.Dispose();
        _stageTarget?.Dispose();
        _stage?.Dispose();
        _blend.Dispose();
        _sampler.Dispose();
        _quad.Dispose();
        _curtain.Dispose();
        _picture.Dispose();
        _vertex.Dispose();
        _factory.Dispose();
        WinrtDevice.Dispose();
        _context.ClearState();
        _context.Flush();
        _context.Dispose();
        Device.Dispose();
    }

    private void DropPreview()
    {
        _previewTarget?.Dispose();
        _preview?.Dispose();
        _preview = null;
        foreach (var t in _previewReads) t?.Dispose();
        _previewPending = false;
    }

    private void DrawPicture(ID3D11ShaderResourceView view, Vector4 dest, Vector4 source, float opacity)
    {
        _context.PSSetShader(_picture);
        _context.PSSetShaderResource(0, view);
        Upload(new Quad { Dest = dest, Source = source, Stage = new(Width, Height), Extra = new(opacity, 0) });
        _context.Draw(4, 0);
        _context.PSSetShaderResource(0, null!);
    }

    private void Upload(Quad quad) => _context.UpdateSubresource(quad, _quad);

    private ID3D11ShaderResourceView? TextView(Bitmap32? text)
    {
        if (ReferenceEquals(text, _textSource)) return _text;
        _text?.Dispose();
        _text = null;
        _textSource = text;
        if (text is null) return null;
        fixed (byte* p = text.Pixels)
        {
            using var texture = Device.CreateTexture2D(
                new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)text.Width, (uint)text.Height, 1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable),
                new SubresourceData((nint)p, (uint)text.Width * 4));
            return _text = Device.CreateShaderResourceView(texture);
        }
    }

    private static Color4 Color(uint rgb) => new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, 1);

    private static string ReadShader()
    {
        using var stream = typeof(StageRenderer).Assembly.GetManifestResourceStream("Stage.hlsl")!;
        return new StreamReader(stream).ReadToEnd();
    }

    // Compiled once per run, so a restart of the graphics card does not wait for the compiler.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> s_shaders = new();

    private static byte[] Compile(string source, string entry, string profile) =>
        s_shaders.GetOrAdd(entry, _ => Compiler.Compile(source, entry, "Stage.hlsl", profile).ToArray());
}
