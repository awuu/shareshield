using System.Runtime.InteropServices;
using ShareShield.Core;
using Vortice.Direct3D11;
using ApiInformation = Windows.Foundation.Metadata.ApiInformation;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace ShareShield.Capture;

[ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IGraphicsCaptureItemInterop
{
    nint CreateForWindow(nint window, in Guid iid);
    nint CreateForMonitor(nint monitor, in Guid iid);
}

[ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDirect3DDxgiInterfaceAccess
{
    nint GetInterface(in Guid iid);
}

/// <summary>Captures exactly one window with Windows.Graphics.Capture and keeps its newest picture on the GPU.</summary>
public sealed class WindowCapture : IDisposable
{
    private static readonly Guid ItemIid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly bool CanHideBorder =
        ApiInformation.IsPropertyPresent("Windows.Graphics.Capture.GraphicsCaptureSession", "IsBorderRequired");

    /// <summary>Windows wants to be asked once before it leaves out the yellow frame around captured windows.</summary>
    private static readonly Task s_borderAccess = Task.Run(async () =>
    {
        try { if (CanHideBorder) await GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless); }
        catch (Exception) { /* The frame stays. It is only on the user's own screen, never on the stage. */ }
    });

    private readonly ID3D11Device _device;
    private readonly IDirect3DDevice _winrtDevice;
    private readonly GraphicsCaptureItem _item;
    private readonly Direct3D11CaptureFramePool _pool;
    private readonly GraphicsCaptureSession _session;
    private Windows.Graphics.SizeInt32 _poolSize;
    private Direct3D11CaptureFrame? _frame;
    private volatile bool _ended;

    public WindowCapture(WindowKey key, ID3D11Device device, IDirect3DDevice winrtDevice)
    {
        Key = key;
        _device = device;
        _winrtDevice = winrtDevice;
        _item = CreateItem(key.Handle);
        _item.Closed += OnClosed;
        _poolSize = AtLeastOne(_item.Size);
        _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(winrtDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _poolSize);
        try { _session = _pool.CreateCaptureSession(_item); }
        catch
        {
            _item.Closed -= OnClosed;
            _pool.Dispose();
            throw;
        }
        _session.IsCursorCaptureEnabled = false;
        if (CanHideBorder)
        {
            s_borderAccess.Wait(1000);
            try { _session.IsBorderRequired = false; }
            catch (Exception e) when (e is UnauthorizedAccessException or COMException) { /* Windows keeps its border. */ }
        }
        try { _session.StartCapture(); }
        catch
        {
            Dispose();
            throw;
        }
    }

    public WindowKey Key { get; }

    /// <summary>Windows ended the capture, usually because the window was closed.</summary>
    public bool HasEnded => _ended;

    public ID3D11Texture2D? Texture { get; private set; }
    public ID3D11ShaderResourceView? View { get; private set; }

    /// <summary>When Windows composed the last picture, on the clock used by <see cref="System.Diagnostics.Stopwatch"/>.</summary>
    public TimeSpan PictureTime { get; private set; }

    /// <summary>The used part of the texture. The rest of it is undefined and must never be drawn.</summary>
    public (float Width, float Height) UsedPart { get; private set; }

    /// <summary>Takes the newest picture, if there is one. Returns true when it changed.</summary>
    public bool Update()
    {
        Direct3D11CaptureFrame? newest = null;
        while (_pool.TryGetNextFrame() is { } next)
        {
            newest?.Dispose();
            newest = next;
        }
        if (newest is null) return false;

        DropPicture();
        _frame = newest;
        PictureTime = newest.SystemRelativeTime;
        var access = newest.Surface.As<IDirect3DDxgiInterfaceAccess>();
        Texture = new ID3D11Texture2D(access.GetInterface(typeof(ID3D11Texture2D).GUID));
        View = _device.CreateShaderResourceView(Texture);
        var size = newest.ContentSize;
        var full = Texture.Description;
        UsedPart = (Math.Min(1f, (float)size.Width / full.Width), Math.Min(1f, (float)size.Height / full.Height));

        size = AtLeastOne(size);
        if (size.Width != _poolSize.Width || size.Height != _poolSize.Height)
        {
            _poolSize = size;
            _pool.Recreate(_winrtDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _poolSize);
        }
        return true;
    }

    /// <summary>Forgets the last picture, so a window that comes back never shows an old one.</summary>
    public void DropPicture()
    {
        View?.Dispose();
        Texture?.Dispose();
        _frame?.Dispose();
        View = null;
        Texture = null;
        _frame = null;
    }

    public void Dispose()
    {
        _item.Closed -= OnClosed;
        try
        {
            _session.Dispose();
            _pool.Dispose();
        }
        catch (COMException) { /* Windows has already ended this capture. */ }
        DropPicture();
    }

    private void OnClosed(GraphicsCaptureItem sender, object args) => _ended = true;

    private static GraphicsCaptureItem CreateItem(nint hwnd)
    {
        var interop = GraphicsCaptureItem.As<IGraphicsCaptureItemInterop>();
        nint abi = interop.CreateForWindow(hwnd, ItemIid);
        try { return GraphicsCaptureItem.FromAbi(abi); }
        finally { Marshal.Release(abi); }
    }

    private static Windows.Graphics.SizeInt32 AtLeastOne(Windows.Graphics.SizeInt32 s) =>
        new() { Width = Math.Max(1, s.Width), Height = Math.Max(1, s.Height) };
}
