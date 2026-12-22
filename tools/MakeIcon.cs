// Makes PCVerdict.ico and the PNG logos from the drawing in Logo.cs. Run tools\make-icon.ps1.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PCVerdict
{
    static class MakeIcon
    {
        [STAThread]
        static int Main(string[] args)
        {
            string dir = args.Length > 0 ? args[0] : ".";
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
            var data = new List<byte[]>();
            foreach (int s in sizes) data.Add(s >= 256 ? Png(Render(s)) : Dib(Render(s)));
            WriteIco(Path.Combine(dir, "PCVerdict.ico"), sizes, data);
            foreach (int s in new[] { 256, 512 }) File.WriteAllBytes(Path.Combine(dir, "logo-" + s + ".png"), Png(Render(s)));
            Console.WriteLine("Wrote PCVerdict.ico, logo-256.png and logo-512.png to " + Path.GetFullPath(dir));
            return 0;
        }

        // the smaller the icon, the thicker its lines
        static double Bold(int size)
        {
            if (size <= 16) return 2.0;
            if (size <= 20) return 1.8;
            if (size <= 24) return 1.6;
            if (size <= 32) return 1.4;
            if (size <= 48) return 1.15;
            return 1;
        }

        static BitmapSource Render(int size)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(size / 110.0, size / 110.0));
                dc.DrawDrawing(Logo.Drawing(Bold(size)));
                dc.Pop();
            }
            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        static byte[] Png(BitmapSource bmp)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }

        // a classic icon image: 32-bit BGRA rows from the bottom up, then an empty 1-bit mask
        static byte[] Dib(BitmapSource bmp)
        {
            int w = bmp.PixelWidth, h = bmp.PixelHeight;
            var conv = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
            var px = new byte[w * h * 4];
            conv.CopyPixels(px, w * 4, 0);
            int maskStride = (w + 31) / 32 * 4;
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(40); bw.Write(w); bw.Write(h * 2); bw.Write((short)1); bw.Write((short)32);
                bw.Write(0); bw.Write(w * h * 4 + maskStride * h); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
                for (int y = h - 1; y >= 0; y--) bw.Write(px, y * w * 4, w * 4);
                bw.Write(new byte[maskStride * h]);
                bw.Flush();
                return ms.ToArray();
            }
        }

        static void WriteIco(string path, int[] sizes, List<byte[]> data)
        {
            using (var bw = new BinaryWriter(File.Create(path)))
            {
                bw.Write((short)0); bw.Write((short)1); bw.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte b = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                    bw.Write(b); bw.Write(b); bw.Write((byte)0); bw.Write((byte)0);
                    bw.Write((short)1); bw.Write((short)32);
                    bw.Write(data[i].Length); bw.Write(offset);
                    offset += data[i].Length;
                }
                foreach (var d in data) bw.Write(d);
            }
        }
    }
}
