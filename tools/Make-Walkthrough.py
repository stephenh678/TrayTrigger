"""Builds the site's walkthrough from the clips TrayTrigger records of itself.

Record first, with a Debug build, TRAYTRIGGER_CAPTURE_DATA pointing at a copy of a library, and ffmpeg on the path:

  TrayTrigger.exe --screenshot-walkthrough <clips>        (every scene; or name some: ... <clips> crop stats)

Then:  python tools/Make-Walkthrough.py <clips> <out-dir> motion|slideshow

"motion" plays the clips; "slideshow" holds a frame of each. Both write <kind>.mp4, .webp and .gif.
"""
import importlib.util
import subprocess
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

spec = importlib.util.spec_from_file_location("site_media", Path(__file__).with_name("Make-SiteMedia.py"))
media = importlib.util.module_from_spec(spec)
spec.loader.exec_module(media)

W, H = media.W, media.H
SW, SH = 1664, 936  # the app's picture in the frame
SX, SY = (W - SW) // 2, 128
FADE = 0.4

# clip, kicker, caption, the clip's part to play (from, to; None for its end), the moments the slideshow holds
SCENES = [
    ("desktop", "Your library", "Every launcher's games in one library.", (0.2, None), (0.8, 4.5)),
    ("smart", "Smart Search", "Ask in plain words. It answers, and changes settings, on your PC.", (0.3, None), (5.5, 12.0)),
    ("couch-strip", "Fullscreen mode", "On the TV, pick and play games and apps with a controller.", (0.2, None), (2.5, 7.0)),
    ("checks", "PC Checks", "Find what causes stutter, and what isn't set up for games.", (0.2, None), (1.0, 6.5)),
    ("tweaks", "Performance Tweaks", "Tune Windows, and undo any change.", (0.0, None), (3.5,)),
    ("profiles", "Performance Profiles", "Optimized or Aggressive: Windows tuned while you play.", (0.1, None), (2.8, 6.0)),
    ("couch-details", "A page for every game", "Details, trailers, screenshots, your notes and a journal.", (0.4, None), (2.5, 7.5, 12.0)),
    ("setup", "Set it up", "Give each game its own profile, cores, HDR and DLSS.", (0.0, None), (3.5, 6.5)),
    ("popup", "Play", "Your scripts run first and say what they did. Then you play.", (0.0, None), (1.0,)),
    ("activity", "Put back", "Per-game settings are put back, and every launch is on the record.", (0.2, None), (2.5,)),
    ("tray", "Launch from the tray", "Right-click the icon. Every store, one menu.", (0.2, None), (3.0,)),
    ("stats", "Play Stats", "How much you played, when, and which games.", (0.0, None), (1.0, 7.0)),
]


def backdrop(kicker, caption):
    """The frame round the app's picture: the site's navy, the caption, and the picture's shadow and border."""
    frame = media.background()
    draw = ImageDraw.Draw(frame)
    draw.text((W / 2, 24), kicker.upper(), font=media.font(21, True), fill=(110, 168, 255), anchor="mt")
    draw.text((W / 2, 56), caption, font=media.font(40), fill=(235, 240, 248), anchor="mt")
    shadow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle([SX, SY + 8, SX + SW, SY + SH + 8], 14, fill=(0, 0, 0, 150))
    shadow = shadow.filter(ImageFilter.GaussianBlur(18))
    frame.paste(shadow, (0, 0), shadow)
    ImageDraw.Draw(frame).rounded_rectangle([SX - 2, SY - 2, SX + SW + 1, SY + SH + 1], 14, outline=(52, 78, 120), width=2)
    return frame


def duration(path):
    out = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", str(path)], capture_output=True, text=True, check=True)
    return float(out.stdout)


def main(clips: Path, out: Path, kind: str):
    fps = 60 if kind == "motion" else 30
    work = out / f"{kind}-parts"
    work.mkdir(parents=True, exist_ok=True)
    mask = Image.new("L", (SW, SH), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, SW - 1, SH - 1], 12, fill=255)
    mask.save(work / "mask.png")
    encode = ["-c:v", "libx264", "-preset", "veryfast", "-crf", "10", "-pix_fmt", "yuv444p"]
    parts = []
    for name, kicker, caption, (start, end), stills in SCENES:
        if end is None:
            end = duration(clips / f"{name}.mkv")
        back = work / f"{name}.png"
        backdrop(kicker, caption).save(back)
        place = f"[1:v]fps={fps},scale={SW}:{SH}:flags=lanczos,format=rgb24[s];[s][2:v]alphamerge[a];[0:v][a]overlay={SX}:{SY}:shortest=1,format=yuv444p[v]"
        if kind == "motion":
            part = work / f"{name}.mkv"
            media.run("-loop", 1, "-framerate", fps, "-i", back, "-ss", start, "-to", end, "-i", clips / f"{name}.mkv", "-loop", 1, "-framerate", fps, "-i", work / "mask.png",
                      "-filter_complex", place, "-map", "[v]", "-t", f"{end - start:.3f}", *encode, part)
            parts.append(part)
            continue
        for n, at in enumerate(stills):
            still, part = work / f"{name}-{n}-shot.png", work / f"{name}-{n}.mkv"
            media.run("-ss", at, "-i", clips / f"{name}.mkv", "-frames:v", 1, still)
            media.run("-loop", 1, "-framerate", fps, "-i", back, "-loop", 1, "-t", 2.8, "-framerate", fps, "-i", still, "-loop", 1, "-framerate", fps, "-i", work / "mask.png",
                      "-filter_complex", place, "-map", "[v]", "-t", 2.8, *encode, part)
            parts.append(part)
    media.end_card().save(work / "end.png")
    media.run("-loop", 1, "-t", 2.8, "-framerate", fps, "-i", work / "end.png", "-vf", "format=yuv444p", *encode, work / "end.mkv")
    parts.append(work / "end.mkv")

    inputs, filters, prev, offset = [], [], "[0:v]", 0.0
    for i, part in enumerate(parts):
        inputs += ["-i", part]
        if i:
            offset += duration(parts[i - 1]) - FADE
            filters.append(f"{prev}[{i}:v]xfade=transition=fade:duration={FADE}:offset={offset:.3f}[x{i}]")
            prev = f"[x{i}]"
    filters.append(f"{prev}format=yuv420p[v]")
    mp4 = out / f"{kind}.mp4"
    media.run(*inputs, "-filter_complex", ";".join(filters), "-map", "[v]", "-r", fps, "-c:v", "libx264", "-preset", "slow", "-crf", "23", "-movflags", "+faststart", mp4)
    # GitHub shows a GIF of no more than 10 MB in a README.
    rate = (15, 6) if kind == "motion" else (10, 6)
    media.run("-i", mp4, "-vf", f"fps={rate[0]},scale=1280:-1:flags=lanczos", "-c:v", "libwebp_anim", "-quality", "60", "-compression_level", "6", "-loop", "0", "-an", out / f"{kind}.webp")
    media.run("-i", mp4, "-vf", f"fps={rate[1]},scale=880:-1:flags=lanczos,split[a][b];[a]palettegen=max_colors=128:stats_mode=diff[p];[b][p]paletteuse=dither=none:diff_mode=rectangle",
              "-loop", "0", out / f"{kind}.gif")
    for ext in ("mp4", "webp", "gif"):
        print(f"{kind}.{ext:5} {(out / f'{kind}.{ext}').stat().st_size / 1e6:.1f} MB")
    print(f"{duration(mp4):.1f} s")


if __name__ == "__main__":
    main(Path(sys.argv[1]), Path(sys.argv[2]), sys.argv[3])
