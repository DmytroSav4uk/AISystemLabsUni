#if WINDOWS
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Maui.Storage;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using StreetFighterML.Components.Services;
using ImageRect = SixLabors.ImageSharp.Rectangle;
using ImageSize = SixLabors.ImageSharp.Size;

#if DEBUG
using SixLabors.ImageSharp.Formats.Png;
#endif

namespace StreetFighterML.Platforms.Windows;

public sealed class WindowsScreenCapture : IScreenCapture
{
    private const int TensorSize = 224;

    // Same zones as in the training notebook
    private const double LeftEnd = 0.45, RightStart = 0.55, BottomCut = 0.82;

    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;
    private const int SRCCOPY = 0x00CC0020;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(
        IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight,
        IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(
        IntPtr hdc, IntPtr hbmp, uint uStartScan, uint cScanLines,
        [Out] byte[] lpvBits, ref BITMAPINFO lpbi, uint uUsage);

    private const uint DIB_RGB_COLORS = 0;
    private const uint BI_RGB = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
    }

    public bool IsSupported => OperatingSystem.IsWindows();

    public ScreenCrops? Capture()
    {
        if (!IsSupported) return null;

        int w = GetSystemMetrics(SM_CXSCREEN);
        int h = GetSystemMetrics(SM_CYSCREEN);
        if (w <= 0 || h <= 0) return null;

        using Image<Rgb24> fullScreen = CapturePrimaryScreenRgb24(w, h);

        int cropH = (int)(h * BottomCut);
        int leftW = (int)(w * LeftEnd);
        int rightX = (int)(w * RightStart);
        int rightW = w - rightX;

        var leftRect = new ImageRect(0, 0, leftW, cropH);
        var rightRect = new ImageRect(rightX, 0, rightW, cropH);

        return new ScreenCrops(
            CropToTensor(fullScreen, leftRect, "left"),
            CropToTensor(fullScreen, rightRect, "right"));
    }

    private static Image<Rgb24> CapturePrimaryScreenRgb24(int width, int height)
    {
        IntPtr hScreenDc = GetDC(IntPtr.Zero);
        IntPtr hMemDc = CreateCompatibleDC(hScreenDc);
        IntPtr hBitmap = CreateCompatibleBitmap(hScreenDc, width, height);
        IntPtr hOldBitmap = SelectObject(hMemDc, hBitmap);

        try
        {
            BitBlt(hMemDc, 0, 0, width, height, hScreenDc, 0, 0, SRCCOPY);

            var bmi = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = width,
                    biHeight = -height, // top-down scanlines
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = BI_RGB
                }
            };

            byte[] bgra = new byte[width * height * 4];
            GetDIBits(hMemDc, hBitmap, 0, (uint)height, bgra, ref bmi, DIB_RGB_COLORS);

            var image = new Image<Rgb24>(width, height);
            image.ProcessPixelRows(accessor =>
            {
                for (int y = 0; y < height; y++)
                {
                    Span<Rgb24> row = accessor.GetRowSpan(y);
                    int srcRow = y * width * 4;
                    for (int x = 0; x < width; x++)
                    {
                        int p = srcRow + x * 4;
                        row[x] = new Rgb24(bgra[p + 2], bgra[p + 1], bgra[p]);
                    }
                }
            });

            return image;
        }
        finally
        {
            SelectObject(hMemDc, hOldBitmap);
            DeleteObject(hBitmap);
            DeleteDC(hMemDc);
            ReleaseDC(IntPtr.Zero, hScreenDc);
        }
    }

    private static float[] CropToTensor(Image<Rgb24> source, ImageRect area, string debugName)
    {
        using Image<Rgb24> cropped = source.Clone(ctx => ctx
            .Crop(area)
            .Resize(new ResizeOptions
            {
                Size = new ImageSize(TensorSize, TensorSize),
                Sampler = KnownResamplers.Triangle
            }));

        var tensor = new float[TensorSize * TensorSize * 3];
        int o = 0;

        cropped.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < TensorSize; y++)
            {
                Span<Rgb24> row = accessor.GetRowSpan(y);
                for (int x = 0; x < TensorSize; x++)
                {
                    Rgb24 px = row[x];
                    tensor[o++] = px.R;
                    tensor[o++] = px.G;
                    tensor[o++] = px.B;
                }
            }
        });

#if DEBUG
        var debugDir = Path.Combine(FileSystem.AppDataDirectory, "debug_crops");
        Directory.CreateDirectory(debugDir);
        cropped.SaveAsPng(Path.Combine(debugDir, $"{debugName}.png"));
#endif

        return tensor;
    }
}
#endif