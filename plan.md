# MtFract improvement plan

What is left of the plan to close the main gaps with Kalle's Fraktaler, Fraktaler 3 and FractalShark.
Each part is independent and can be done in its own session and commit. The recommended order is:

| # | Part | Gain | Size |
|---|---|---|---|
| 1 | Pipe frames straight to ffmpeg | A video file with no folder of PNGs | Small |
| 2 | Keyframe zoom video (render keyframes, interpolate the frames) | About 50x faster videos | Medium |
| 4 | Extended-exponent deltas (floatexp) | Zoom deeper than 1e-290 | Large |

Part 2 uses part 1's encoder if it exists, but it can also write PNGs.

Already done (see the git history and README): part 3, bilinear approximation (`ca25607`), and part 5, perturbation
on the GPU (`3a851aa`, `06b65ef`, `4986a9a`). Loaded PNGs and the last render now show while they render (`647eb76`).

### Findings from the done parts that still matter
- BLA (`MtFract/Bla.cs`) skips nothing at the depths used now (1e-11 to 1e-12): it is valid only while |d| < eps |Z|,
  and |dc| is already about eps there. Each render samples 144 pixels and uses BLA only when they skip >= 80%.
  The papers' eps = 2^-24 changed 26-32% of the pixels on those views; 2^-40 changes 0 to 0.001%.
- GPU perturbation is float (`MandelGpu.TryRenderPerturbationFloat`), used by Options > Use GPU while the pixel spacing
  is >= 1e-45 (`MIN_FLOAT_PERTURB_STEP`). It renders in vertical strips that show as they finish, and a pause keeps
  the finished strips. AA samples run on the GPU too. RTX 4060: deep121g 0.95 s vs 13.4 s on 16-core AVX-512.
- Float changes many chaotic filament pixels but 0 pixels in smooth areas, so the bench measure that must be 0 is
  `Plot.CountSmoothDifferences`, not the raw count of differing pixels.
- The double GPU shader (`eGpuMode.DeepDouble`, IeeeStrictness) is bit-identical to the CPU, kept as a reference.

- GPU deeper than 1e-30 (2026-12-16): the float shader keeps dc and the deltas times 2^S (`MandelGpu.DeltaScaleExp`,
  S <= 58 because the compiler may reorder (d * 2^-S) * d into d * d * 2^-S). Float perturbation now runs down to a
  pixel spacing of 1e-45. Bench view `deep4e28` (back6-6635.png, 4.34e28, 1M iterations, 1280x666): CPU 27.8 s,
  GPU 1.85 s, 4.3% of pixels off by more than 1% (the `deep` view: 4.8%), and the pictures look the same.
  `MTFRACT_BENCH_PICS=<folder>` saves each bench phase's picture. Use GPU is on by default when there is a GPU.

### Small leftovers from the done parts (optional)
- BLA: find a real deep test location (1e-30 to 1e-100 with structure) to measure the gain; SIMD BLA.
- GPU: a floatexp shader for views below 1e-45 (pairs with part 4); a persistent-thread queue against warp divergence.
- The first deep121g CPU bench phase is always about 18 s and later ones about 13.5 s. Not understood yet.

## Project facts a new session needs

- The app is .NET 10 WinForms (`net10.0-windows`) with `HighDpiMode.SystemAware`, so sizes are in physical pixels.
  Build with `dotnet build MtFract -c Release`, or run with `dotnet run --project MtFract -c Release`.
  A running MtFract.exe locks the Release folder, so close the app before you build.
- The working tree mixes LF and CRLF line endings. `Plot.cs` is LF and `FractalFile.cs` is CRLF.
  Use the Edit tool rather than regex scripts that assume `\r\n`.
- Commit or push only when the user asks. Commits end with
  `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- `--bench [runs] [view]` renders fixed views with every engine and checks that the iteration counts are identical.
  Run it after any kernel change (part 4). It must still pass, or the differences must be explained.
- `--fresh` starts at the whole set. Without it, the last render is restored from `%APPDATA%\MtFract\settings.json`,
  and its picture (`last.png` in the same folder) shows while it renders.
  Back up both files before tests that render, and restore them afterwards.
- Errors go to `MtFract Errors.txt` next to the exe (`cErrlog.cs`). Repeats are throttled, so check this file after tests.
- Scratch test projects (console apps that reference the Debug build) go in the session's scratchpad, not the repo.

### Code map

| File | What matters here |
|---|---|
| `MtFract/Plot.cs` (~2270 lines) | `CalcPlot(bool)` (line ~768) starts a render. The render loop is `CalcMandelbrotColumns` (~1270-1500): GPU strips first, then the CPU columns. `_pixStepX/_pixStepY` is the pixel spacing in double. `PrepareReferenceOrbit(refCol, refRow)` (~1602) uses the middle pixel. `MandelPerturb.ComputeColumn(...)` is called at ~1474. `IsDeepView()` (~1589) and `PERTURB_RELATIVE_STEP = 1e-13` decide between perturbation and double. `MIN_PIXEL_STEP = 1e-290` (~159) clamps the zoom (~1054). `int[][] plot` and `byte[][] fracPlot` hold the iteration counts and smooth fractions per column. `_pixels` is the BGR byte buffer, `FlushPixelsToBitmap` copies it into `_bmpPlot`, and `CopyPlotBitmap()` returns a copy. Adaptive AA is in `RefineAdaptiveAa` / `RunAaSamples` / `RunAaSamplesGpu`. Progress uses `SetProgress(eProgressPhase, total, samples)` and `_progressDone`. |
| `MtFract/MandelPerturb.cs` (~670 lines) | `ReferenceOrbit.Compute(cr, ci, bits, maxIter, cancel)` stores Z(n) as `double[] Zr, Zi`. The kernels are scalar `Iterate`, `ComputeColumn` (AVX-512 x8, 2x8, AVX2 x4) and `ComputePoints` (used by AA). They rebase when \|z\| < \|d\| or the reference runs out. The SIMD kernels must stay bit-identical to scalar `Iterate` (no FMA). |
| `MtFract/Bla.cs` | The BLA table and its scalar perturbation loop. |
| `MtFract/MandelGpu.cs` (~880 lines) | ComputeSharp shaders: shallow float/double, perturbation double (reference) and float, AA point lists. |
| `MtFract/MandelSimd.cs` | The plain double kernel for shallow views. |
| `MtFract/BigFloat.cs` | Arbitrary-precision coordinates. `_complexRect.x0B/y0B` are the BigFloat corners. |
| `MtFract/frmMain.cs` (~2300 lines) | The series driver: `tmrSeries_Tick` (~904) starts the next frame when `RenderStatus == Render_Finished`. `RenderNextInSeries()` (~972) sets `_params.ZoomVal` and calls `AdjustPanRectForZoom(zoom, ZoomCenterScreenPt())`. The zoom center stays at its screen position, it is not moved to the middle. After a render, `updatePlotInfoInUiThread` (~2276) calls `saveLastRender()` and, during a series, `saveNextPic()` (~1318), which calls `saveImage(file, format)`. The ▶/⏸ button is `_btnSeries`. |
| `MtFract/SeriesData.cs` | `eZoomType` (Manual, SeriesIn, SeriesOut, SeriesPan), `ZoomVal` (1.01), `ZoomCenter`, `SavePath`, `SavePrefix`, `Format`, `NextSaveFile`, `AntiAlias`. |
| `MtFract/frmSeries.cs` / `.Designer.cs` | The "Save Zoom Series" window (300x414, OK/Cancel at y=381). It raises the events Applied, SaveRequested and LoadRequested. |
| `MtFract/FractalFile.cs` | The `.mtfract` JSON format. `ZoomSeriesInfo` is the series section, add new series settings there (nullable, so old files still load). |
| `README.md`, `Install-ffmpeg.md` | Update the docs with each part. |

---

## Part 1: Pipe frames straight to ffmpeg

**Goal:** a series can write `zoom.mp4` directly. The PNG frames become optional.

### Design
- New file `MtFract/VideoEncoder.cs`: `sealed class VideoEncoder : IDisposable`.
  - `Start(string ffmpegPath, string outFile, int width, int height, int fps, int crf)` starts
    `ffmpeg -y -f rawvideo -pix_fmt bgr24 -s {w}x{h} -r {fps} -i - -c:v libx264 -preset slow -crf {crf} -pix_fmt yuv420p "{outFile}"`
    with `RedirectStandardInput = true`, `UseShellExecute = false` and `CreateNoWindow = true`.
    Read stderr asynchronously and keep the last ~50 lines for error messages, or ffmpeg blocks when its pipe fills.
  - `WriteFrame(byte[] bgr, int stride, int w, int h)` writes the rows without the stride padding.
    Write on a background task with a bounded queue (2-3 frames) so the next render isn't held up by encoding.
  - `Finish()` closes stdin, waits for exit and throws with the stderr tail if the exit code isn't 0.
  - Width and height are already even (ffmpeg's yuv420p needs that).
- Finding ffmpeg: look for a setting (`AppSettings.FfmpegPath`), then `ffmpeg.exe` on PATH, then a folder next to the exe.
  If none is found, show a message that links to Install-ffmpeg.md and fall back to image files.
- Getting the pixels: add `Plot.CopyPixels(byte[] dest)` or expose a read-only copy of `_pixels`, `_pixStride`, `_pixW` and `_pixH`.
  Take the copy on the UI thread in `updatePlotInfoInUiThread`, where `saveNextPic()` is called now.
- UI in frmSeries: an "Output" group with radio buttons for Images / Video / Both, plus FPS (default 60) and Quality CRF (default 16).
  The video file name defaults to `{SavePath}\{SavePrefix}.mp4`.
  Save these in `SeriesData` and in `ZoomSeriesInfo` (`output`, `fps`, `crf`, all nullable).
- Life cycle: start the encoder when the series starts (`btnSeries_Click` / frmSeries OK).
  Finish it when the series stops (Zoom > Manual), and also on pause, FormClosing and errors. If a series is paused
  and played again, start a new numbered file (`zoom_002.mp4`), because appending to an mp4 is not possible.
  The title bar shows `Video: N frames`.

### Steps
1. Write VideoEncoder and test it from a scratch console app with 120 synthetic frames. Check the result with `ffprobe`.
2. Add the pixel copy to Plot and hook the encoder into the series code in frmMain.
3. Add the frmSeries controls and the SeriesData/ZoomSeriesInfo fields. Update the round-trip tests of `.mtfract`.
4. Update README (Making a zoom video) and Install-ffmpeg.md.

### Done when
- A 300-frame series at 1920x1080 writes a playable mp4 whose frame count matches. Check with `ffprobe -count_frames`.
- Stopping mid-series leaves a valid file.
- With no ffmpeg, the user gets a clear message and image files are still written.

---

## Part 2: Keyframe zoom video

**Goal:** make a deep zoom video from about 2 renders per doubling of zoom, instead of about 70 (1.01x per frame).
This is the method used by Kalle's Fraktaler with KF MovieMaker or zoomasm.

### How it works
1. **Keyframes:** render a zoom-out sequence, starting at the deepest view (the current view, or a chosen end zoom)
   and widening by a factor K each time (K = 2 by default) until the whole set is in view.
   Every keyframe is centered exactly on the target point.
   Render each keyframe larger than the video frame (a margin factor M = 2, so 3840x2160 for HD video).
   That gives the interpolation real detail to scale down from, and works as anti-aliasing.
   Turn MtFract's adaptive AA off for keyframes, or leave it on as an option.
2. **Frames:** for a video frame at zoom level t (between keyframes k and k+1, the finer one first),
   draw keyframe k+1 scaled up by s, where s runs from 1 to K. Then draw keyframe k scaled by s/K on top of it,
   in the middle, where it covers the centre 1/K of the frame. Scaling is plain bilinear (or bicubic) sampling
   from the large keyframes. Blend the edge of the inner keyframe over a few pixels so the seam doesn't show.
3. **Timing:** zoom per frame is constant in log scale. `frames = ln(totalZoom) / ln(zoomPerFrame)`,
   where zoomPerFrame comes from the user's "seconds per doubling" (default 1 s, so 60 frames per doubling at 60 fps).
   The video runs from the whole set inward, the reverse of the keyframe render order.
   An option can make it end with a hold of a few seconds on the deepest frame.

### Design
- New file `MtFract/KeyframeVideo.cs`:
  - `KeyframeSet`: the folder, keyframe size, K, the target center (BigFloat strings, like `.mtfract`), the deepest height
    and the keyframe count. Write it as `keyframes.json` next to the keyframe PNGs (`key0000.png` = the deepest).
    A run can then be resumed after a stop, and the frames can be made again with other timing without rerendering.
  - `FrameInterpolator`: loads 2 keyframes at a time (LockBits into byte arrays, and keep only the 2-3 needed in memory)
    and makes frame i into a BGR buffer. Use `Parallel.For` over rows.
  - The output goes to part 1's VideoEncoder, or to numbered PNGs if part 1 isn't done.
- Rendering keyframes runs through the normal `CalcPlot` path. Add a new `eZoomType.Keyframes` to the series driver in
  frmMain (`RenderNextInSeries`): set the view directly to center = target, height = deepest height * K^k,
  instead of `AdjustPanRectForZoom` (which keeps the point fixed on screen, not centered).
  Use the same exact-center formula as `buildFractalFile` (center from `x0B + height*W/H/2`).
  Render at the keyframe size without resizing the window. `Plot` must render to a size other than `picFractal`
  (check how `_mustResize` and PlotRect work; this is the risky part of the design).
- Colors must not change between keyframes: keep the iteration limit and color cycling fixed for the whole set,
  and warn if the deepest view needs more iterations than the shallower ones use (one fixed limit is simplest).
- UI: in frmSeries, a new radio button "Keyframe video" with: K (2 / 4), keyframe margin (1.5 / 2), seconds per doubling,
  end hold seconds, and the button **Make video from keyframes** (for reruns). Progress in the title bar:
  `Keyframe 7/41`, then `Video frame 1200/2460`.
- Save the settings in `ZoomSeriesInfo` (nullable fields).

### Steps
1. Make Plot render a view at a given size and center without touching the window, and test it from a scratch app
   (render 3840x2160 while the window is 1920x1080).
2. Write the keyframe loop with keyframes.json and resume.
3. Write FrameInterpolator and test it on a set of about 10 keyframes. Compare a few interpolated frames with real renders
   at the same zoom (expect small differences; look for seams and jumps between keyframes).
4. Connect it to the encoder, then add the UI, the settings and the README section.

### Done when
- A zoom to 1e-12 (about 40 keyframes) makes a smooth 60 fps video with no visible seams or jumps at keyframe changes.
- The total time is at least 20x lower than the 1.01x series to the same depth.
- A run stopped halfway resumes from keyframes.json.

### Limits to write in README
- Interpolated frames are slightly softer than full renders between keyframes, and color cycling over time isn't possible
  (the colors are fixed into the keyframes).
- The 1.01x series stays as the "full render per frame" option.

---

## Part 4: Extended-exponent deltas (floatexp), deeper than 1e-290

**Goal:** zoom past `MIN_PIXEL_STEP = 1e-290`. Kalle's Fraktaler and Fraktaler 3 go to 1e-100000 and beyond.

### Background
Below about 1e-300, dc and d underflow in double. The fix is a "floatexp" number: a double mantissa (or a float)
plus a separate int (or long) exponent. Only the deltas need it, Z(n) stays in double because |Z| <= 2.
It's 5-10x slower than double, so use it only when needed:
- Plain double while the pixel spacing is above ~1e-290 (as now).
- Below that, "scaled double" first: the deltas are stored as double times a fixed scale 2^S. This works while |d|
  stays in range, and needs a rescale when it grows. Kalle's Fraktaler calls this the "long double / scaled" path.
- Full floatexp only where scaled double can't handle it (or simply use floatexp below 1e-290 for a first version).

### Design
- New file `MtFract/FloatExp.cs`: `readonly struct FloatExp { double m; long e; }` with normalize, +, -, *,
  compare, ToDouble and FromBigFloat. Unit-test it against BigFloat in a scratch app.
- Perturbation kernel `IterateFloatExp` (scalar first) and a column version, parallel over columns.
  Rebasing is the same as now. |z|^2 for escape is computed in double after adding Z(n) (the sum is no longer tiny).
- Plot: replace `_pixStepX/_pixStepY` (double) with a FloatExp pixel spacing when deep, and remove the
  `MIN_PIXEL_STEP` clamp (~1054) for perturbation. Check every place that does `double` math on the step:
  `PrepareReferenceOrbit` (BigFloat + FromDouble(step*refCol)), `BitsForStep`, the zoom label (`FormatMagnification`),
  pan and zoom with the mouse, `buildFractalFile` (`r.height` is a double), the series zoom, AA offsets.
  The view height must become BigFloat or FloatExp in those places. This is the largest part of the job; list them all
  first with a grep for `height`, `_pixStep`, `iterStep` and `MIN_PIXEL_STEP`.
- `.mtfract`: the view height is already text, so it can hold `1e-500`. Check that reading it doesn't go through double.
- BLA would need a FloatExp version of its table for this range. Leave BLA off below 1e-290 at first.
- GPU: float perturbation stops at a pixel spacing of 1e-45 (`MIN_FLOAT_PERTURB_STEP`), and the CPU renders below that.
  No change needed for part 4; a GPU floatexp shader can come later and share this type.

### Steps
1. FloatExp and its tests.
2. Make the view height and pixel step deep-safe in Plot and frmMain. Test that existing views still give identical
   counts (`--bench`).
3. The FloatExp kernel and the render path below 1e-290.
4. Test at 1e-350 and 1e-1000 with a known location (find a published deep location with its coordinates, or zoom
   into a minibrot), with the reference precision (`BitsForStep`) scaled up.
5. README: the depth limit and the speed below 1e-290.

### Done when
- A zoom to 1e-500 renders correctly (no blank or blocky picture), saves and reopens from `.mtfract`,
  and the title shows the zoom.
- Views above 1e-290 are unchanged in speed and counts.

---

## Open questions for the user before starting
- Part 1: is H.264 mp4 enough, or are H.265 or lossless (FFV1) also wanted?
- Part 2: should keyframes always start from the current view as the deepest point, or should there be a separate
  "end zoom" setting?
- Part 4: is a small, visible-only-on-close-inspection difference from today's exact counts acceptable for the speed?
