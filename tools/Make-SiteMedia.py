"""Builds the website's screenshots and walkthrough from a folder of TrayTrigger captures.

Capture first, with a Debug build and TRAYTRIGGER_CAPTURE_DATA pointing at a copy of a library
(roaming and local inside), into one folder <shots>:

  TrayTrigger.exe --screenshot-library "Poster Grid" <shots>\\library.png collections
  TrayTrigger.exe --screenshot-tray-menu <shots>\\tray.png
  TrayTrigger.exe --screenshot-tools <shots>\\tools.png "Large Icons" real
  TrayTrigger.exe --screenshot-activity <shots>\\activity.png
  TrayTrigger.exe --screenshot-play-stats <shots>\\playstats.png month prev
  TrayTrigger.exe --screenshot-campaign <shots>\\campaign 292030 "The Witcher 3: Wild Hunt — Remastered"
  TrayTrigger.exe --screenshot-fullscreen <shots>\\fs "The Witcher 3: Wild Hunt — Remastered"

Then:  python tools/Make-SiteMedia.py <shots>        (writes site/assets; needs Pillow and ffmpeg)

Captures are taken at 125%, so every still is 1.25x its width in the page and stays sharp on high-DPI screens.
Crop boxes are in capture pixels and assume that scale; check the stills after a layout change.
"""
import shutil
import subprocess
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "site" / "assets"
W, H, FPS = 1920, 1080, 30


def crop(src: Path, box, dest: str, quality=None):
    img = Image.open(src).convert("RGB").crop(box)
    out = ASSETS / dest
    if dest.endswith(".jpg"):
        img.save(out, quality=quality or 86, optimize=True, progressive=True)
    else:
        img.save(out, optimize=True)
    print(f"{dest:28} {img.size[0]}x{img.size[1]}  (shown at {round(img.size[0] / 1.25)}x{round(img.size[1] / 1.25)})")
    return img


def font(size, bold=False):
    for name in (["seguisb.ttf", "segoeuib.ttf"] if bold else ["segoeui.ttf"]):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default()


def background():
    """The site's dark navy, a little lighter at the top."""
    bg = Image.new("RGB", (W, H))
    top, bottom = (16, 30, 54), (8, 14, 28)
    draw = ImageDraw.Draw(bg)
    for y in range(H):
        t = y / (H - 1)
        draw.line([(0, y), (W, y)], fill=tuple(round(a + (b - a) * t) for a, b in zip(top, bottom)))
    return bg


def slide(img: Image.Image, kicker: str, caption: str):
    frame = background()
    draw = ImageDraw.Draw(frame)
    kf, cf = font(22, True), font(40)
    draw.text((W / 2, 38), kicker.upper(), font=kf, fill=(110, 168, 255), anchor="mt")
    draw.text((W / 2, 72), caption, font=cf, fill=(235, 240, 248), anchor="mt")
    # The shot, as large as fits under the caption, with a soft shadow and a thin border.
    max_w, max_h = W - 160, H - 170
    scale = min(max_w / img.width, max_h / img.height, 1.6)
    shot = img.resize((round(img.width * scale), round(img.height * scale)), Image.LANCZOS)
    x, y = (W - shot.width) // 2, 140 + (max_h - shot.height) // 2
    shadow = Image.new("RGBA", (shot.width + 80, shot.height + 80), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle([40, 48, shot.width + 40, shot.height + 48], 14, fill=(0, 0, 0, 150))
    frame.paste(shadow.filter(ImageFilter.GaussianBlur(18)), (x - 40, y - 40), shadow.filter(ImageFilter.GaussianBlur(18)))
    mask = Image.new("L", shot.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, shot.width - 1, shot.height - 1], 12, fill=255)
    frame.paste(shot, (x, y), mask)
    draw.rounded_rectangle([x - 1, y - 1, x + shot.width, y + shot.height], 12, outline=(52, 78, 120), width=2)
    return frame


def end_card():
    frame = background()
    draw = ImageDraw.Draw(frame)
    icon = Image.open(ASSETS / "app_icon.png").convert("RGBA").resize((150, 150), Image.LANCZOS)
    frame.paste(icon, ((W - 150) // 2, 300), icon)
    draw.text((W / 2, 490), "TrayTrigger", font=font(84, True), fill=(80, 150, 255), anchor="mt")
    draw.text((W / 2, 600), "Open-source game launcher for Windows", font=font(40), fill=(235, 240, 248), anchor="mt")
    draw.text((W / 2, 660), "Launch from the tray. Let Windows adapt to the game.", font=font(30), fill=(170, 185, 210), anchor="mt")
    draw.text((W / 2, 760), "stephenh678.github.io/TrayTrigger", font=font(30), fill=(110, 168, 255), anchor="mt")
    return frame


def run(*args):
    subprocess.run(["ffmpeg", "-v", "error", "-y", *map(str, args)], check=True)


def main(shots: Path):
    c, fs = shots / "campaign", shots / "fs"

    # Stills for the page.
    library = crop(shots / "library.png", (9, 0, 1698, 1071), "library-current.png")
    crop(shots / "tools.png", (104, 128, 1152, 632), "closeup-tools.png")
    crop(shots / "activity.png", (104, 195, 1152, 830), "closeup-activity.png")
    stats = crop(shots / "playstats.png", (252, 45, 1322, 866), "play-stats.png")
    media = crop(c / "details-media.png", (9, 38, 1173, 955), "game-details-media.png")
    crop(fs / "fullscreen.png", (0, 0, 1920, 1080), "fullscreen.jpg")
    crop(fs / "fullscreen-details.png", (0, 0, 1920, 1080), "fullscreen-details.jpg")
    # The page shows the full-screen pair at 1280x720.
    for name in ("fullscreen.jpg", "fullscreen-details.jpg"):
        Image.open(ASSETS / name).resize((1280, 720), Image.LANCZOS).save(ASSETS / name, quality=86, optimize=True, progressive=True)

    def open_rgb(p, box=None):
        img = Image.open(p).convert("RGB")
        return img.crop(box) if box else img

    overview_full = open_rgb(c / "details-overview-full.png")
    scenes = [
        (library, "01 · Your library", "All your games in one library, from every launcher."),
        (open_rgb(shots / "tray.png", (82, 68, 426, 716)), "02 · Launch", "Right-click the tray. Every store, one menu."),
        (open_rgb(c / "details-overview.png", (9, 38, 1173, 790)), "03 · A page for every game", "A hero banner, Play, your play time and the Steam rating."),
        (overview_full.crop((9, 400, 1173, overview_full.height - 115)), "04 · Everything at a glance", "Details, news, and your PC beside the game's requirements."),
        (media, "05 · New in 2.1 · Media", "Trailers and screenshots from Steam, played right there."),
        (open_rgb(c / "details-performance.png", (9, 38, 1173, 1000)), "06 · Set it up", "Each game gets its own profile, cores, HDR and display."),
        (open_rgb(c / "launch-popup.png"), "07 · Play", "Your scripts run first and say what they did. Then you play."),
        (open_rgb(c / "activity-played.png", (104, 40, 1152, 600)), "08 · Put back", "Per-game settings are put back, and every launch is on the record."),
        (stats, "09 · New in 2.1 · Play Stats", "How much you played, when, and which games."),
        (open_rgb(fs / "fullscreen.png"), "10 · Couch & TV", "Full screen for the TV. Pick and play with a controller."),
    ]

    work = shots / "walkthrough"
    shutil.rmtree(work, ignore_errors=True)
    work.mkdir()
    stills = []
    for n, (img, kicker, caption) in enumerate(scenes):
        p = work / f"{n:02}.png"
        slide(img, kicker, caption).save(p)
        stills.append(p)
    p = work / "end.png"
    end_card().save(p)
    stills.append(p)

    # Each scene holds 2.6 s, the end card 3 s, with a 0.5 s crossfade between them.
    hold, fade, last = 2.6, 0.5, 3.0
    inputs, filters = [], []
    for i, s in enumerate(stills):
        d = last if i == len(stills) - 1 else hold + fade
        inputs += ["-loop", "1", "-t", f"{d}", "-framerate", str(FPS), "-i", s]
    prev, offset = "[0:v]", 0.0
    for i in range(1, len(stills)):
        offset += hold
        out = f"[x{i}]"
        filters.append(f"{prev}[{i}:v]xfade=transition=fade:duration={fade}:offset={offset:.2f}{out}")
        prev = out
    filters.append(f"{prev}format=yuv420p[v]")
    mp4 = ASSETS / "walkthrough.mp4"
    run(*inputs, "-filter_complex", ";".join(filters), "-map", "[v]", "-r", FPS,
        "-c:v", "libx264", "-preset", "slow", "-crf", "24", "-movflags", "+faststart", mp4)
    # The WebP and GIF the page falls back to (and the README shows), at 1280x720.
    run("-i", mp4, "-vf", "fps=10,scale=1280:-1:flags=lanczos", "-c:v", "libwebp_anim", "-quality", "60", "-compression_level", "6",
        "-loop", "0", "-an", ASSETS / "walkthrough.webp")
    run("-i", mp4, "-vf", "fps=6,scale=1024:-1:flags=lanczos,split[a][b];[a]palettegen=max_colors=128:stats_mode=diff[p];[b][p]paletteuse=dither=none:diff_mode=rectangle",
        "-loop", "0", ASSETS / "walkthrough.gif")
    for name in ("walkthrough.mp4", "walkthrough.webp", "walkthrough.gif"):
        print(f"{name:28} {(ASSETS / name).stat().st_size / 1e6:.1f} MB")


if __name__ == "__main__":
    main(Path(sys.argv[1]))
