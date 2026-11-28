# Installing ffmpeg for MtFract

MtFract saves zoom frames as numbered PNG or BMP files. [ffmpeg](https://ffmpeg.org/) turns those
frames into a video. ffmpeg is not included with MtFract, so install it separately.

These steps install the **full build** of ffmpeg from Gyan.dev, which includes the `libx264`
encoder used in the example command. Windows 10 or 11, 64-bit, is required.

## 1. Open an administrator terminal

1. Press the **Start** key, type `PowerShell`.
2. Right-click **Windows PowerShell** and choose **Run as administrator**.
3. Click **Yes** on the User Account Control prompt.

## 2. Install ffmpeg for all users

Paste this into the administrator PowerShell window and press Enter:

```powershell
winget install --id Gyan.FFmpeg --exact --scope machine
```

winget downloads about 100 MB and installs to:

```
C:\Program Files\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\ffmpeg-9.1-full_build\bin
```

The folder name contains the version (`9.1` here), so it changes when the package is updated.

## 3. Check the install

Close the administrator window, open a **new** normal PowerShell window (the PATH change only applies
to new windows), and run:

```powershell
ffmpeg -version
```

The first line should start with `ffmpeg version 9.1` or later. If you see
`'ffmpeg' is not recognized`, the PATH has not updated. Restart the computer or sign out and back in,
then try again.

## 4. Remove a duplicate install (if you have one)

If you first installed ffmpeg without administrator rights, winget also keeps a copy for your user
account. Two copies can confuse which version runs. To remove the user copy, run this in a normal
PowerShell window:

```powershell
winget uninstall --id Gyan.FFmpeg --scope user
```

Then run `ffmpeg -version` again to confirm the remaining copy works.

## 5. Make a video from MtFract frames

Open a PowerShell window in the folder that contains the frames (for example
`MandelPic0001.png`, `MandelPic0002.png`, ...) and run:

```powershell
ffmpeg -framerate 60 -i MandelPic%04d.png -c:v libx264 -preset slow -crf 16 -pix_fmt yuv420p zoom.mp4
```

For a lossless master file, use:

```powershell
ffmpeg -framerate 60 -i MandelPic%04d.png -c:v ffv1 -level 3 zoom_master.mkv
```

## Updating or removing ffmpeg

Update to the newest version with the same administrator window:

```powershell
winget upgrade --id Gyan.FFmpeg
```

Remove it:

```powershell
winget uninstall --id Gyan.FFmpeg --scope machine
```

## Other ways to install

- Without administrator rights, use the normal (user-scope) install:
  `winget install --id Gyan.FFmpeg --exact --scope user`
- Download a build yourself from [gyan.dev](https://www.gyan.dev/ffmpeg/builds/) or
  [ffmpeg.org](https://ffmpeg.org/download.html), unzip it anywhere, and run it by its full path.

## Licence

ffmpeg is free software, but this build is GPL because it includes `libx264`. It is not part of
MtFract, which runs ffmpeg as a separate program. See the [FFmpeg legal page](https://ffmpeg.org/legal.html)
for details.
