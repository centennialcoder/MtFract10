# MtFract

A fast, multi-threaded Mandelbrot set explorer for Windows, written in C# (.NET 10, WinForms).

It renders with every CPU core and SIMD (AVX-512 or AVX2), can zoom far past the limits of
`double` using perturbation theory, and can save numbered frames of an automatic zoom for making
zoom videos.

## Features

- **Fast CPU rendering**: all cores in parallel, with AVX-512 (8 pixels per instruction) or AVX2 (4)
  where available. Points inside the main cardioid and period-2 bulb are skipped.
- **Deep zoom by perturbation**: one reference point is iterated in arbitrary precision and every
  other pixel as a small difference from it in `double`, with rebasing to avoid glitches. This
  works down to widths of about 1e-290. Shallow views automatically use plain `double`.
- **Optional GPU rendering** (DirectX 12 compute shader via ComputeSharp), for shallow views.
  It is off by default, because single precision is only accurate for shallow views.
- **Smooth coloring**: fractional iteration counts, so colors blend between bands instead of
  stepping (`n − log₂(ln|z|)`, see `MtFract/SmoothIter.cs`).
- **Adaptive anti-aliasing**: only pixels whose color differs from a neighbor get extra samples
  (2×2 up to 8×8, default 4×4), so edges and filaments are smoothed while flat areas cost nothing.
- **Color maps**: Fractint-style `.map` files (in `ColorMaps/`), with linear, geometric or
  exponential color cycling.
- **Zoom series**: zooms in automatically by a fixed factor per frame and saves each frame as a
  numbered PNG (or BMP), ready to assemble into a video.
- The title bar shows the total magnification, e.g. `Zoom 10.4Kx`.

## Requirements

- Windows 10 or 11, 64-bit
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (or Visual Studio with .NET 10)
- Optional: a DirectX 12 GPU for the GPU option

## Build and run

```powershell
git clone https://github.com/centennialcoder/MtFract10.git
cd MtFract10
dotnet run --project MtFract -c Release
```

Or open `MtFract.sln` in Visual Studio. The `ColorMaps` folder is copied next to the exe on build.

## Using it

| Action | How |
|---|---|
| Zoom | Mouse wheel over the picture (zooms around the pointer) |
| Pan | Drag the picture |
| Undo the pending pan/zoom | Right-click |
| Render the new view | **Render** button |
| Back to the whole set | **Restart** button |
| Recolor without re-rendering | **Refresh** button |
| Anti-aliasing on/off | **AA** button (right of Refresh); applies to the current picture right away |
| Anti-aliasing quality | Options > Anti-aliasing samples |
| Play / pause the zoom series | ▶ / ⏸ button (right of AA); pause waits for the current frame to be saved |
| Iteration limit | Depth drop-down on the toolbar |
| Coordinates, size, render time, engine | Options > Parameters |
| Color map and cycling | Options > Colors, File > Open Color Map |
| Precision | Options > Precision > Double or Perturbation (deep zoom, default) |
| GPU / smooth coloring | Options > Use GPU, Options > Smooth coloring |

### Making a zoom video

1. Open **Zoom > Series In (Auto)**. Choose **Zoom In**, set the zoom factor per frame (e.g. 1.01),
   and set the center: type it, or click **Get Center** and then click the point on the picture.
   Set the save folder, file prefix and format (PNG is the default).
2. Click **OK**. The series runs by itself: each finished frame is saved as `MandelPic0001.png`,
   `MandelPic0002.png`, ... and the next frame starts. **Zoom > Manual** stops it.
3. Assemble the frames with [ffmpeg](https://ffmpeg.org/) (see [Install-ffmpeg.md](Install-ffmpeg.md) for installing it):

```powershell
ffmpeg -framerate 60 -i MandelPic%04d.png -c:v libx264 -preset slow -crf 16 -pix_fmt yuv420p zoom.mp4
```

At 1.01x per frame, zooming in by 10¹⁰ takes about 2,300 frames (about 38 s at 60 fps).
Anti-aliasing and smooth coloring both reduce flicker and make the video compress much better.

## Command line

| Option | Effect |
|---|---|
| `--bench [runs]` | Benchmark mode: renders fixed views (full set, zoomed, deep) with each engine, `runs` times each (default 5), checks that every engine gives identical iteration counts, and appends the results to `MtFract bench.txt` next to the exe |
| `--nogpu` | Keeps DirectX out of the process entirely |

## Project layout

| Path | Contents |
|---|---|
| `MtFract/Plot.cs` | Render loop, pan/zoom, pixel buffer, choice of engine |
| `MtFract/MandelSimd.cs` | AVX-512 / AVX2 `double` kernel |
| `MtFract/MandelPerturb.cs` | Reference orbit and perturbation kernels (scalar, x4, x8, 2x8) |
| `MtFract/MandelGpu.cs` | GPU compute shader (float and double) |
| `MtFract/SmoothIter.cs` | Fractional iteration counts for smooth coloring |
| `MtFract/BigFloat.cs` | Arbitrary-precision coordinates for deep zoom |
| `MtFract/Coloring.cs` | Color maps and color cycling |
| `MtFract/frmMain.cs` | Main window, mouse handling, series and benchmark driver |
| `ColorMaps/` | Color map files |
| `BenchmarkSuite1/` | Separate micro-benchmarks |

## License

MIT. See [LICENSE](LICENSE).
