using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GeminiWallpaperCompanion
{
    internal static class ImageProcessor
    {
        private static readonly System.Drawing.Color BaseDarkColor = System.Drawing.Color.FromArgb(13, 17, 26);

        public static Bitmap LoadStaticImage(string filePath)
        {
            return LoadStaticImage(filePath, 0);
        }

        public static Bitmap LoadStaticImage(string filePath, int maxDimension)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return null;
            }

            // Try WIC first (supports PNG, JPG, BMP, GIF, WebP natively on Win10/11 without locking file)
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    BitmapDecoder decoder = BitmapDecoder.Create(
                        fs,
                        BitmapCreateOptions.PreservePixelFormat,
                        BitmapCacheOption.OnLoad);

                    if (decoder.Frames != null && decoder.Frames.Count > 0)
                    {
                        BitmapSource source = decoder.Frames[0];
                        if (maxDimension > 0 && (source.PixelWidth > maxDimension || source.PixelHeight > maxDimension))
                        {
                            double scale = Math.Min((double)maxDimension / source.PixelWidth, (double)maxDimension / source.PixelHeight);
                            TransformedBitmap scaled = new TransformedBitmap();
                            scaled.BeginInit();
                            scaled.Source = source;
                            scaled.Transform = new ScaleTransform(scale, scale);
                            scaled.EndInit();
                            source = scaled;
                        }

                        FormatConvertedBitmap converted = new FormatConvertedBitmap();
                        converted.BeginInit();
                        converted.Source = source;
                        converted.DestinationFormat = PixelFormats.Pbgra32;
                        converted.EndInit();

                        int w = converted.PixelWidth;
                        int h = converted.PixelHeight;
                        if (w > 0 && h > 0)
                        {
                            Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                            BitmapData data = bmp.LockBits(
                                new Rectangle(0, 0, w, h),
                                ImageLockMode.WriteOnly,
                                System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                            try
                            {
                                converted.CopyPixels(System.Windows.Int32Rect.Empty, data.Scan0, data.Stride * h, data.Stride);
                            }
                            finally
                            {
                                bmp.UnlockBits(data);
                            }
                            return bmp;
                        }
                    }
                }
            }
            catch
            {
            }

            // Fallback to GDI+
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (Image img = Image.FromStream(fs, false, false))
                {
                    int targetW = img.Width;
                    int targetH = img.Height;
                    if (maxDimension > 0 && (targetW > maxDimension || targetH > maxDimension))
                    {
                        double scale = Math.Min((double)maxDimension / targetW, (double)maxDimension / targetH);
                        targetW = Math.Max(1, (int)Math.Round(targetW * scale));
                        targetH = Math.Max(1, (int)Math.Round(targetH * scale));
                    }

                    Bitmap bmp = new Bitmap(targetW, targetH, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(img, 0, 0, targetW, targetH);
                    }
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }

        public static Bitmap RenderWallpaper(Bitmap source, int width, int height, string fitMode, int dimPercent, int blurRadius)
        {
            if (width < 1) width = 1;
            if (height < 1) height = 1;

            Bitmap result = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.Clear(BaseDarkColor);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                if (source == null)
                {
                    DrawFallbackAurora(g, width, height);
                }
                else
                {
                    RectangleF destRect = ComputeDestRect(source.Width, source.Height, width, height, fitMode);
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(
                            source,
                            new PointF[]
                            {
                                new PointF(destRect.Left, destRect.Top),
                                new PointF(destRect.Right, destRect.Top),
                                new PointF(destRect.Left, destRect.Bottom)
                            },
                            new RectangleF(0, 0, source.Width, source.Height),
                            GraphicsUnit.Pixel,
                            ia);
                    }
                }
            }

            if (blurRadius > 0)
            {
                Bitmap blurred = ApplyFastBlur(result, blurRadius);
                result.Dispose();
                result = blurred;
            }

            if (dimPercent > 0)
            {
                if (dimPercent > 75) dimPercent = 75;
                int alpha = (int)Math.Round(dimPercent * 2.55);
                if (alpha > 0)
                {
                    using (Graphics g = Graphics.FromImage(result))
                    using (SolidBrush dimBrush = new SolidBrush(System.Drawing.Color.FromArgb(alpha, 0, 0, 0)))
                    {
                        g.FillRectangle(dimBrush, 0, 0, width, height);
                    }
                }
            }

            return result;
        }

        private static RectangleF ComputeDestRect(int sw, int sh, int dw, int dh, string fitMode)
        {
            if (sw <= 0 || sh <= 0)
            {
                return new RectangleF(0, 0, dw, dh);
            }

            if (string.Equals(fitMode, "Stretch", StringComparison.OrdinalIgnoreCase))
            {
                return new RectangleF(0, 0, dw, dh);
            }

            if (string.Equals(fitMode, "Center", StringComparison.OrdinalIgnoreCase))
            {
                float x = (dw - sw) / 2.0f;
                float y = (dh - sh) / 2.0f;
                return new RectangleF(x, y, sw, sh);
            }

            double scaleX = (double)dw / sw;
            double scaleY = (double)dh / sh;
            double scale;

            if (string.Equals(fitMode, "Contain", StringComparison.OrdinalIgnoreCase))
            {
                scale = Math.Min(scaleX, scaleY);
            }
            else
            {
                // Cover (default)
                scale = Math.Max(scaleX, scaleY);
            }

            float w = (float)(sw * scale);
            float h = (float)(sh * scale);
            float left = (dw - w) / 2.0f;
            float top = (dh - h) / 2.0f;
            return new RectangleF(left, top, w, h);
        }

        private static void DrawFallbackAurora(Graphics g, int width, int height)
        {
            using (System.Drawing.Drawing2D.LinearGradientBrush bg = new System.Drawing.Drawing2D.LinearGradientBrush(
                new Rectangle(0, 0, width, height),
                System.Drawing.Color.FromArgb(14, 18, 32),
                System.Drawing.Color.FromArgb(20, 26, 48),
                45f))
            {
                g.FillRectangle(bg, 0, 0, width, height);
            }

            DrawRadialGlow(g, width * 0.25f, height * 0.28f, width * 0.55f, System.Drawing.Color.FromArgb(110, 56, 132, 255));
            DrawRadialGlow(g, width * 0.78f, height * 0.65f, width * 0.52f, System.Drawing.Color.FromArgb(95, 138, 92, 246));
            DrawRadialGlow(g, width * 0.52f, height * 0.85f, width * 0.45f, System.Drawing.Color.FromArgb(65, 34, 197, 194));
        }

        private static void DrawRadialGlow(Graphics g, float cx, float cy, float radius, System.Drawing.Color centerColor)
        {
            if (radius < 4f) return;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(cx - radius, cy - radius, radius * 2f, radius * 2f);
                using (PathGradientBrush pgb = new PathGradientBrush(path))
                {
                    pgb.CenterColor = centerColor;
                    pgb.SurroundColors = new System.Drawing.Color[] { System.Drawing.Color.FromArgb(0, centerColor.R, centerColor.G, centerColor.B) };
                    g.FillEllipse(pgb, cx - radius, cy - radius, radius * 2f, radius * 2f);
                }
            }
        }

        public static void GenerateSampleAuroraImage(string outputPath)
        {
            if (string.IsNullOrEmpty(outputPath))
            {
                return;
            }
            string dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            int w = 1920;
            int h = 1080;
            using (Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                    using (System.Drawing.Drawing2D.LinearGradientBrush baseGrad = new System.Drawing.Drawing2D.LinearGradientBrush(
                        new Rectangle(0, 0, w, h),
                        System.Drawing.Color.FromArgb(10, 14, 24),
                        System.Drawing.Color.FromArgb(18, 22, 42),
                        135f))
                    {
                        g.FillRectangle(baseGrad, 0, 0, w, h);
                    }

                    DrawRadialGlow(g, w * 0.22f, h * 0.26f, 760f, System.Drawing.Color.FromArgb(145, 59, 130, 246));
                    DrawRadialGlow(g, w * 0.76f, h * 0.34f, 720f, System.Drawing.Color.FromArgb(130, 147, 51, 234));
                    DrawRadialGlow(g, w * 0.50f, h * 0.78f, 680f, System.Drawing.Color.FromArgb(110, 20, 184, 166));
                    DrawRadialGlow(g, w * 0.50f, h * 0.48f, 440f, System.Drawing.Color.FromArgb(75, 99, 102, 241));

                    // Subtle starfield
                    Random rng = new Random(42);
                    for (int i = 0; i < 160; i++)
                    {
                        float sx = (float)(rng.NextDouble() * w);
                        float sy = (float)(rng.NextDouble() * h);
                        float size = (float)(1.0 + rng.NextDouble() * 2.2);
                        int alpha = 60 + rng.Next(130);
                        using (SolidBrush star = new SolidBrush(System.Drawing.Color.FromArgb(alpha, 230, 240, 255)))
                        {
                            g.FillEllipse(star, sx, sy, size, size);
                        }
                    }
                }
                bmp.Save(outputPath, ImageFormat.Png);
            }
        }

        private static Bitmap ApplyFastBlur(Bitmap source, int radius)
        {
            if (radius <= 0)
            {
                return new Bitmap(source);
            }

            bool downscale = radius >= 6 && source.Width >= 64 && source.Height >= 64;
            int workW = downscale ? Math.Max(1, source.Width / 2) : source.Width;
            int workH = downscale ? Math.Max(1, source.Height / 2) : source.Height;
            int effectiveRadius = downscale ? Math.Max(1, radius / 2) : radius;

            Bitmap work = new Bitmap(workW, workH, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(work))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(source, 0, 0, workW, workH);
            }

            BoxBlur3Pass(work, effectiveRadius);

            if (!downscale)
            {
                return work;
            }

            Bitmap upscaled = new Bitmap(source.Width, source.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(upscaled))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(work, 0, 0, source.Width, source.Height);
            }
            work.Dispose();
            return upscaled;
        }

        private static void BoxBlur3Pass(Bitmap bmp, int radius)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            if (w <= 1 || h <= 1 || radius <= 0)
            {
                return;
            }

            BitmapData data = bmp.LockBits(
                new Rectangle(0, 0, w, h),
                ImageLockMode.ReadWrite,
                System.Drawing.Imaging.PixelFormat.Format32bppPArgb);

            try
            {
                int stride = data.Stride;
                byte[] src = new byte[stride * h];
                byte[] tmp = new byte[stride * h];
                Marshal.Copy(data.Scan0, src, 0, src.Length);

                for (int pass = 0; pass < 3; pass++)
                {
                    BoxBlurHorizontal(src, tmp, w, h, stride, radius);
                    BoxBlurVertical(tmp, src, w, h, stride, radius);
                }

                Marshal.Copy(src, 0, data.Scan0, src.Length);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        private static void BoxBlurHorizontal(byte[] src, byte[] dst, int w, int h, int stride, int r)
        {
            int kernel = r * 2 + 1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                int sumB = 0;
                int sumG = 0;
                int sumR = 0;

                for (int i = -r; i <= r; i++)
                {
                    int x = i < 0 ? 0 : (i >= w ? w - 1 : i);
                    int idx = row + x * 4;
                    sumB += src[idx];
                    sumG += src[idx + 1];
                    sumR += src[idx + 2];
                }

                for (int x = 0; x < w; x++)
                {
                    int outIdx = row + x * 4;
                    dst[outIdx] = (byte)(sumB / kernel);
                    dst[outIdx + 1] = (byte)(sumG / kernel);
                    dst[outIdx + 2] = (byte)(sumR / kernel);
                    dst[outIdx + 3] = 255;

                    int addX = x + r + 1;
                    if (addX >= w) addX = w - 1;
                    int remX = x - r;
                    if (remX < 0) remX = 0;

                    int addIdx = row + addX * 4;
                    int remIdx = row + remX * 4;

                    sumB += src[addIdx] - src[remIdx];
                    sumG += src[addIdx + 1] - src[remIdx + 1];
                    sumR += src[addIdx + 2] - src[remIdx + 2];
                }
            }
        }

        private static void BoxBlurVertical(byte[] src, byte[] dst, int w, int h, int stride, int r)
        {
            int kernel = r * 2 + 1;
            for (int x = 0; x < w; x++)
            {
                int colOffset = x * 4;
                int sumB = 0;
                int sumG = 0;
                int sumR = 0;

                for (int i = -r; i <= r; i++)
                {
                    int y = i < 0 ? 0 : (i >= h ? h - 1 : i);
                    int idx = y * stride + colOffset;
                    sumB += src[idx];
                    sumG += src[idx + 1];
                    sumR += src[idx + 2];
                }

                for (int y = 0; y < h; y++)
                {
                    int outIdx = y * stride + colOffset;
                    dst[outIdx] = (byte)(sumB / kernel);
                    dst[outIdx + 1] = (byte)(sumG / kernel);
                    dst[outIdx + 2] = (byte)(sumR / kernel);
                    dst[outIdx + 3] = 255;

                    int addY = y + r + 1;
                    if (addY >= h) addY = h - 1;
                    int remY = y - r;
                    if (remY < 0) remY = 0;

                    int addIdx = addY * stride + colOffset;
                    int remIdx = remY * stride + colOffset;

                    sumB += src[addIdx] - src[remIdx];
                    sumG += src[addIdx + 1] - src[remIdx + 1];
                    sumR += src[addIdx + 2] - src[remIdx + 2];
                }
            }
        }
    }
}
