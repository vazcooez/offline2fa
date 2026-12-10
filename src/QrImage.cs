using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Offline2FA
{
    /// <summary>Reads QR codes from pictures, the clipboard and the screen. Nothing is saved to disk.</summary>
    static class QrImage
    {
        /// <summary>Larger pictures (for example phone photos) are scaled down to about this many pixels first.</summary>
        const int MaxPixels = 16000000;

        public static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

        public static bool IsImageFile(string path)
        {
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            return Array.IndexOf(Extensions, ext) >= 0;
        }

        public static List<string> FromFile(string path)
        {
            // Read the bytes first so the file is not kept locked by GDI+.
            using (var stream = new MemoryStream(File.ReadAllBytes(path)))
            using (var image = Image.FromStream(stream))
                return FromImage(image);
        }

        /// <summary>Codes in the image on the clipboard; null when the clipboard holds no image.</summary>
        public static List<string> FromClipboard()
        {
            Image image = null;
            try
            {
                if (Clipboard.ContainsImage()) image = Clipboard.GetImage();
                else if (Clipboard.ContainsFileDropList())
                {
                    foreach (string path in Clipboard.GetFileDropList())
                        if (IsImageFile(path)) return FromFile(path);
                }
            }
            catch (ExternalException)
            {
                return null;
            }
            if (image == null) return null;
            using (image) return FromImage(image);
        }

        public static List<string> FromImage(Image image)
        {
            int w = image.Width, h = image.Height;
            if ((long)w * h > MaxPixels)
            {
                double f = Math.Sqrt((double)MaxPixels / ((long)w * h));
                w = Math.Max(1, (int)(w * f));
                h = Math.Max(1, (int)(h * f));
            }
            // Draw onto white so transparent backgrounds read as light, and to get a known pixel format.
            using (var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    g.DrawImage(image, 0, 0, w, h);
                }
                return FromBitmap(bitmap);
            }
        }

        /// <summary>Captures every monitor and looks for codes. Safe to call from a background thread.</summary>
        public static List<string> FromScreen()
        {
            Rectangle bounds = SystemInformation.VirtualScreen;
            if (bounds.Width <= 0 || bounds.Height <= 0) return new List<string>();
            using (var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                    g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
                return FromBitmap(bitmap);
            }
        }

        static List<string> FromBitmap(Bitmap bitmap)
        {
            int w = bitmap.Width, h = bitmap.Height;
            byte[] gray = new byte[w * h];
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] row = new byte[w * 4];
            try
            {
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    int o = y * w;
                    for (int x = 0, i = 0; x < w; x++, i += 4)
                        gray[o + x] = (byte)((row[i] * 117 + row[i + 1] * 601 + row[i + 2] * 306) >> 10); // B, G, R
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
                Array.Clear(row, 0, row.Length);
            }
            try
            {
                return QrDecoder.Decode(gray, w, h);
            }
            finally
            {
                Array.Clear(gray, 0, gray.Length);
            }
        }
    }
}
