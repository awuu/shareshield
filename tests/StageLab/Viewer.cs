using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShareShield.Capture;
using ShareShield.Core;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace StageLab;

/// <summary>Watches one window the way a meeting app does, and gives access to its pixels.</summary>
internal sealed unsafe class Viewer : IDisposable
{
    private static readonly string[] AllowedPrograms = ["StageLab", "ShareShield", "ShareShield-Portable"];
    private readonly StageRenderer _gpu = new(software: false);
    private readonly WindowCapture _capture;
    private ID3D11Texture2D? _read;

    public Viewer(nint hwnd)
    {
        if (!DesktopReader.TryGetKey(hwnd, out var key)) throw new InvalidOperationException("No such window.");
        // The lab may look only at its own windows and at ShareShield.
        string program = System.Diagnostics.Process.GetProcessById((int)key.ProcessId).ProcessName;
        if (!AllowedPrograms.Any(p => program.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Refusing to capture a window of " + program);
        _capture = new WindowCapture(key, _gpu.Device, _gpu.WinrtDevice);
    }

    /// <summary>When the last picture was composed.</summary>
    public TimeSpan PictureTime => _capture.PictureTime;

    /// <summary>The watched window is gone.</summary>
    public bool HasEnded => _capture.HasEnded;

    public delegate void PixelReader(uint* pixels, int stride, int width, int height);

    /// <summary>Hands the newest picture to <paramref name="read"/>. Returns false when nothing new arrived.</summary>
    public bool TryRead(PixelReader read)
    {
        if (!_capture.Update()) return false;
        var source = _capture.Texture!;
        var d = source.Description;
        if (_read is null || _read.Description.Width != d.Width || _read.Description.Height != d.Height)
        {
            _read?.Dispose();
            _read = _gpu.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, d.Width, d.Height, 1, 1,
                BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        }
        var context = _gpu.Device.ImmediateContext;
        context.CopyResource(_read, source);
        var map = context.Map(_read, 0, MapMode.Read);
        int width = (int)Math.Round(d.Width * _capture.UsedPart.Width), height = (int)Math.Round(d.Height * _capture.UsedPart.Height);
        read((uint*)map.DataPointer, (int)map.RowPitch / 4, width, height);
        context.Unmap(_read, 0);
        return true;
    }

    public bool WaitAndRead(PixelReader read, int timeoutMs = 3000)
    {
        long end = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < end)
        {
            if (TryRead(read)) return true;
            Thread.Sleep(5);
        }
        return false;
    }

    public void SavePng(string path)
    {
        // A second picture is taken when it comes, so the file shows the settled window.
        BitmapSource? image = null;
        PixelReader copy = (p, stride, w, h) =>
            image = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, (nint)p, stride * 4 * h, stride * 4);
        if (!WaitAndRead(copy)) throw new TimeoutException("The window gave no picture.");
        for (int i = 0; i < 10; i++) WaitAndRead(copy, 40);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image!));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    public void Dispose()
    {
        _capture.Dispose();
        _read?.Dispose();
        _gpu.Dispose();
    }

    public static uint ReadClock(uint* pixels, int stride, int x, int y)
    {
        uint value = 0;
        for (int i = 0; i < LabWindow.ClockBits; i++)
        {
            uint p = pixels[(y + LabWindow.ClockCell / 2) * stride + x + i * LabWindow.ClockCell + LabWindow.ClockCell / 2];
            if ((p & 0xFF) > 127) value |= 1u << i;
        }
        return value;
    }

    /// <summary>Age of a clock reading in milliseconds.</summary>
    public static int Age(uint clock) => (int)((LabWindow.Clock - clock) & ((1 << LabWindow.ClockBits) - 1));
}
