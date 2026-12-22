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
- **Bilinear approximation (BLA)** for very deep zooms: a table built from the reference orbit lets
  a pixel skip many iterations at once while its difference from the reference is tiny. It pays
  off well below about 1e-20; at shallower depths (such as 1e-11 with 65,536 iterations) it
  skips almost nothing, so each render first tries it on 144 sample pixels and uses it only when
  they skip at least 80% of their iterations. Otherwise the SIMD loops are used, unchanged.
- **GPU rendering** (DirectX 12 compute shaders via ComputeSharp), on by default when a GPU is found
  (Options > Use GPU; the choice is remembered in settings.json, not in pictures).
  Shallow views render directly in single precision. Deep views (down to a pixel spacing of 1e-45) are
  rendered by perturbation in single precision, with the reference orbit from the CPU, and so are
  their anti-aliasing samples. Below a spacing of 1e-20 the deltas are kept scaled up by a power of two,
  so they don't fall out of float's range (which ends near 1e-38). On an RTX 4060 that is about 14x faster than 16 AVX-512 cores
  (a 121G view at 3828x1994 with 65,536 iterations and 2x2 AA: 54 s on the CPU, 4 s on the GPU).
  Pixels in smooth areas come out the same; only pixels inside chaotic filaments, whose counts jump
  between neighbours anyway, can differ. Deeper than 1e-45 the CPU renders.
- **Smooth coloring**: fractional iteration counts, so colors blend between bands instead of
  stepping (`n − log₂(ln|z|)`, see `MtFract/SmoothIter.cs`).
- **Adaptive anti-aliasing**: only pixels whose color differs from a neighbor get extra samples
  (2×2 up to 8×8, default 4×4), so edges and filaments are smoothed while flat areas cost nothing.
  A quick 2×2 pass is shown first. The fine pass then adds the rest of the samples, so the total work
  is the same as a single pass.
- **Progress** in the title bar, updated every second: `Calculating 88%`, `AA 2x2 40%`, `Fine detail 4x4 37%`.
- **Color maps**: Fractint-style `.map` files (in `ColorMaps/`), with linear, geometric or
  exponential color cycling. A map can have any number of colors (Fractint itself reads only the first 256);
  the default, `Mark1024.map`, has 1024. `MtMapEditor` creates and edits maps without MtFract running.
- **Zoom series**: zooms in automatically by a fixed factor per frame and saves each frame as a
  numbered PNG (or BMP), ready to assemble into a video.
- **Save and restore**: pictures are saved as JSON (`.mtfract`) with everything needed to render them
  again, and the last rendered picture is restored when the program starts. Saved PNGs carry the same
  data, so any saved picture or video frame can be reopened.
- **Export** of the location to Kalle's Fraktaler (`.kfr`) and Fractint (`.par`).
- The default picture is 1920×1080. The picture's width and height are always even, as video encoders need.
- The title bar shows the total magnification, e.g. `Zoom 10.4K`.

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
| Anti-aliasing quality | Options > Anti-aliasing samples, or the radio buttons in Save Zoom Series |
| Play / pause the zoom series | ▶ / ⏸ button (right of AA); pause waits for the current frame to be saved |
| Iteration limit | Depth drop-down on the toolbar |
| Coordinates, size, render time, engine | Options > Parameters |
| Color map and cycling | Options > Colors, File > Open Color Map |
| Create or edit a color map on its own | `dotnet run --project MtMapEditor -c Release`, or `MtMapEditor.exe [file.map]` |
| Precision | Options > Precision > Double or Perturbation (deep zoom, default); Bilinear approximation (on by default, used only where it is faster) |
| GPU / smooth coloring | Options > Use GPU, Options > Smooth coloring |
| Picture size (4K, HD, or follow the window) | Window Size menu |
| Save / open a picture's settings | File > Save Fractal, File > Open Fractal (`.mtfract`, a PNG saved by MtFract, or an old `.txt`) |
| Save the picture | File > Save Image As, or File > Save Next Image (the series' next numbered file) |
| Export the location | File > Export > Kalle's Fraktaler (`.kfr`) or Fractint (`.par`) |

### Files

- **`.mtfract`** (File > Save Fractal) is JSON. It holds the picture size, the view's center and height
  (coordinates as text, with all their digits), the iteration limit, precision, smooth coloring,
  anti-aliasing, the color map with its colors, and the zoom series settings. Any section can be left out;
  opening a file changes only what it contains.
- **Last picture**: after every render, the same data is written to `%APPDATA%\MtFract\settings.json`
  (with the window position) and restored on the next start. Start with `--fresh` to begin at the whole set.
- **PNG files** saved by MtFract (Save Image As, Save Next Image, series frames) contain the picture's data
  in a PNG text chunk, so File > Open Fractal can reopen them exactly.
- **Export** writes the location, iteration limit and colors for other programs. They color differently,
  so the pictures will not match exactly.

### Making a zoom video

1. Open **Zoom > Series In (Auto)** (the **Save Zoom Series** window). Choose **Zoom In**, set the zoom
   factor per frame (e.g. 1.01), and set the center: type it, or click **Get Center** and then click the
   point on the picture. Set the save folder (default `Pictures\MtFract`), file prefix, format (PNG is the
   default) and anti-aliasing. **Save...** and **Load...** keep these zoom settings in a file of their own.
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
| `--bench [runs] [view]` | Benchmark mode: renders fixed views (full set, zoomed, deep, and deep121g: the 121G Seahorse view at 3828x1994 with 65,536 iterations, at most 2 timed runs) with each engine, `runs` times each (default 5), checks that every exact engine gives identical iteration counts, reports how many pixels BLA changes, and appends the results to `MtFract bench.txt` next to the exe. With a view name (`full`, `zoom`, `deep`, `deep121g`) only that view runs |
| `--nogpu` | Keeps DirectX out of the process entirely |
| `--fresh` | Starts at the whole set instead of the last rendered picture |
| *file* | Opens a `.mtfract` file, a PNG saved by MtFract, or an old `.txt` file at startup |

## Project layout

| Path | Contents |
|---|---|
| `MtFract/Plot.cs` | Render loop, pan/zoom, pixel buffer, choice of engine |
| `MtFract/MandelSimd.cs` | AVX-512 / AVX2 `double` kernel |
| `MtFract/MandelPerturb.cs` | Reference orbit and perturbation kernels (scalar, x4, x8, 2x8) |
| `MtFract/Bla.cs` | Bilinear approximation table and its scalar perturbation loop |
| `MtFract/MandelGpu.cs` | GPU compute shader (float and double) |
| `MtFract/SmoothIter.cs` | Fractional iteration counts for smooth coloring |
| `MtFract/FractalFile.cs` | `.mtfract` JSON format, `settings.json`, PNG text chunks, `.kfr`/`.par` export |
| `MtFract/BigFloat.cs` | Arbitrary-precision coordinates for deep zoom |
| `MtFract/Coloring.cs` | Color maps and color cycling |
| `MtFract/frmMain.cs` | Main window, mouse handling, series and benchmark driver |
| `MtFract/frmColorMap.cs` | Color map editor form, shared with `MtMapEditor` |
| `ColorMaps/` | Color map files |
| `MtMapEditor/` | Stand-alone color map editor |
| `BenchmarkSuite1/` | Separate micro-benchmarks |

## License

MIT. See [LICENSE](LICENSE).
