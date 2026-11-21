using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using MtFract;

namespace BenchmarkSuite1
{
    [MemoryDiagnoser]
    public class BenchmarkMandelbrot
    {
        private Coloring _coloring;

        [GlobalSetup]
        public void Setup()
        {
            _coloring = new Coloring();
        }

        [Benchmark(Description = "MandNumber double precision - typical pixel")]
        public int MandNumber_Double_TypicalPixel()
        {
            // Typical values from Mandelbrot set calculation
            double r0 = -0.5;
            double i0 = 0.0;
            int renderDepth = 256;
            
            int cnt = 1;
            double rnew = r0, inew = i0, rsq = r0 * r0, isq = i0 * i0;

            while ((cnt < renderDepth) && ((rsq + isq) < 4d))
            {
                inew = 2 * rnew * inew + i0;
                rnew = rsq - isq + r0;
                rsq = rnew * rnew;
                isq = inew * inew;
                cnt++;
            }

            return cnt;
        }

        [Benchmark(Description = "MandNumber double precision - deep pixel")]
        public int MandNumber_Double_DeepPixel()
        {
            // Deep zoom pixel with many iterations
            double r0 = -0.748;
            double i0 = 0.099;
            int renderDepth = 256;
            
            int cnt = 1;
            double rnew = r0, inew = i0, rsq = r0 * r0, isq = i0 * i0;

            while ((cnt < renderDepth) && ((rsq + isq) < 4d))
            {
                inew = 2 * rnew * inew + i0;
                rnew = rsq - isq + r0;
                rsq = rnew * rnew;
                isq = inew * inew;
                cnt++;
            }

            return cnt;
        }

        [Benchmark(Description = "MandNumber decimal precision - typical pixel")]
        public int MandNumber_Decimal_TypicalPixel()
        {
            decimal r0 = -0.5m;
            decimal i0 = 0.0m;
            int renderDepth = 256;
            
            int cnt = 1;
            decimal rnew = r0, inew = i0;

            while ((cnt < renderDepth) && ((rnew * rnew + inew * inew) < 4.0m))
            {
                decimal rlast = rnew;
                rnew = rlast * rlast - inew * inew + r0;
                inew = 2 * rlast * inew + i0;
                cnt++;
            }

            return cnt;
        }

        [Benchmark(Description = "MandNumber decimal precision - deep pixel")]
        public int MandNumber_Decimal_DeepPixel()
        {
            decimal r0 = -0.748m;
            decimal i0 = 0.099m;
            int renderDepth = 256;
            
            int cnt = 1;
            decimal rnew = r0, inew = i0;

            while ((cnt < renderDepth) && ((rnew * rnew + inew * inew) < 4.0m))
            {
                decimal rlast = rnew;
                rnew = rlast * rlast - inew * inew + r0;
                inew = 2 * rlast * inew + i0;
                cnt++;
            }

            return cnt;
        }

        [Benchmark(Description = "ColorLookup - in set (black)")]
        public Color ColorLookup_InSet()
        {
            return _coloring.ColorLookup(256, 256);
        }

        [Benchmark(Description = "ColorLookup - typical iteration")]
        public Color ColorLookup_TypicalIteration()
        {
            return _coloring.ColorLookup(42, 256);
        }

        [Benchmark(Description = "ColorLookup - various iterations")]
        public Color ColorLookup_VariousIterations()
        {
            Color result = Color.Black;
            for (int i = 0; i < 256; i++)
            {
                result = _coloring.ColorLookup(i, 256);
            }
            return result;
        }

        [Benchmark(Description = "ColorLookup - repeated calls (cache simulation)")]
        public Color ColorLookup_RepeatedCalls()
        {
            Color result = Color.Black;
            // Simulate repeated lookups of same values (typical during rendering)
            for (int iter = 0; iter < 10; iter++)
            {
                for (int i = 0; i < 256; i += 4)
                {
                    result = _coloring.ColorLookup(i, 256);
                }
            }
            return result;
        }

        [Benchmark(Description = "ColorLookup - full 640x480 render simulation")]
        public int ColorLookup_FullRenderSimulation()
        {
            int pixelCount = 0;
            // Simulate typical render with iteration counts distributed 0-256
            for (int col = 0; col < 640; col++)
            {
                for (int row = 0; row < 480; row++)
                {
                    int iterCount = (col + row) % 256;
                    Color c = _coloring.ColorLookup(iterCount, 256);
                    if (c != Color.Black) pixelCount++;
                }
            }
            return pixelCount;
        }

        [Benchmark(Description = "Coordinate step calculation")]
        public decimal CoordinateStepCalculation()
        {
            decimal complexWidth = 2.6m;
            int pixelCount = 640;
            decimal step = complexWidth / pixelCount;
            return step;
        }

        [Benchmark(Description = "Mandelbrot column simulation - 100 pixels")]
        public int MandelbrotColumn_100Pixels()
        {
            int result = 0;
            // Simulate calculating a column of 100 pixels
            for (int row = 0; row < 100; row++)
            {
                double r0 = -0.5 + (row * 0.001);
                double i0 = 0.1 + (row * 0.002);
                
                int cnt = 1;
                double rnew = r0, inew = i0, rsq = r0 * r0, isq = i0 * i0;

                while ((cnt < 256) && ((rsq + isq) < 4d))
                {
                    inew = 2 * rnew * inew + i0;
                    rnew = rsq - isq + r0;
                    rsq = rnew * rnew;
                    isq = inew * inew;
                    cnt++;
                }
                result += cnt;
            }
            return result;
        }

        [Benchmark(Description = "Bitmap SetPixel operations - 100 pixels")]
        public void BitmapSetPixel_100Pixels()
        {
            using (Bitmap bmp = new Bitmap(640, 480, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            {
                // Simulate setting 100 pixels
                for (int i = 0; i < 100; i++)
                {
                    Color color = _coloring.ColorLookup(i, 256);
                    bmp.SetPixel(i, i % 480, color);
                }
            }
        }

        [Benchmark(Description = "Bitmap LockBits operations - 100 pixels")]
        public void BitmapLockBits_100Pixels()
        {
            using (Bitmap bmp = new Bitmap(640, 480, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            {
                BitmapData bmpData = bmp.LockBits(
                    new Rectangle(0, 0, bmp.Width, bmp.Height),
                    ImageLockMode.WriteOnly,
                    PixelFormat.Format24bppRgb);

                unsafe
                {
                    byte* ptr = (byte*)bmpData.Scan0;
                    int stride = bmpData.Stride;

                    for (int i = 0; i < 100; i++)
                    {
                        Color color = _coloring.ColorLookup(i, 256);
                        int x = i;
                        int y = i % 480;
                        
                        int offset = y * stride + x * 3;
                        ptr[offset] = color.B;
                        ptr[offset + 1] = color.G;
                        ptr[offset + 2] = color.R;
                    }
                }

                bmp.UnlockBits(bmpData);
            }
        }

        [Benchmark(Description = "Bitmap LockBits full column - 480 pixels")]
        public void BitmapLockBits_FullColumn_480Pixels()
        {
            using (Bitmap bmp = new Bitmap(640, 480, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            {
                BitmapData bmpData = bmp.LockBits(
                    new Rectangle(0, 0, bmp.Width, bmp.Height),
                    ImageLockMode.WriteOnly,
                    PixelFormat.Format24bppRgb);

                unsafe
                {
                    byte* ptr = (byte*)bmpData.Scan0;
                    int stride = bmpData.Stride;
                    int col = 0;

                    for (int row = 0; row < 480; row++)
                    {
                        Color color = _coloring.ColorLookup(row, 256);
                        
                        int offset = row * stride + col * 3;
                        ptr[offset] = color.B;
                        ptr[offset + 1] = color.G;
                        ptr[offset + 2] = color.R;
                    }
                }

                bmp.UnlockBits(bmpData);
            }
        }
    }
}