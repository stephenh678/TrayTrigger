"""Makes the website's and README's pictures from the stills TrayTrigger takes of itself.

Take them first, with a Debug build and TRAYTRIGGER_CAPTURE_DATA pointing at a copy of a library (roaming and local inside):

  TrayTrigger.exe --screenshot-walkthrough <stills> stills
  TrayTrigger.exe --screenshot-theme-edit customize preview <stills>\\theme.png      (a copy with a theme of its own on)

Then:  python tools/Make-SiteMedia.py <stills>        (writes site/assets; needs Pillow)

Cards and dialogs are drawn at twice their size, so they stay sharp on high-DPI screens: the page shows them at half.
Crop boxes are in picture pixels; check the pictures after a layout change. tools/Make-Walkthrough.py makes the video.
"""
import subprocess
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "site" / "assets"
W, H, FPS = 1920, 1080, 30


def crop(src: Path, box, dest: str, width=None):
    """A part of a still (all of it when box is None), no wider than width."""
    img = Image.open(src).convert("RGB")
    if box:
        img = img.crop(box)
    if width and img.width > width:
        img = img.resize((width, round(img.height * width / img.width)), Image.LANCZOS)
    out = ASSETS / dest
    if dest.endswith(".jpg"):
        img.save(out, quality=88, subsampling=0, optimize=True, progressive=True)
    else:
        img.save(out, optimize=True)
    print(f"{dest:28} {img.width}x{img.height}  {out.stat().st_size / 1000:.0f} KB")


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


def rounded(img, radius):
    mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, img.width - 1, img.height - 1], radius, fill=255)
    return mask


def social_preview(stills: Path):
    """The card a link to the site shows: 1280x640, drawn at twice that."""
    w, h = 2560, 1280
    card = background().resize((w, h))
    glow = Image.new("RGB", (w, h), (30, 95, 192))
    spot = Image.new("L", (w, h), 0)
    ImageDraw.Draw(spot).ellipse([1000, -300, 2900, 1300], fill=90)
    card.paste(glow, (0, 0), spot.filter(ImageFilter.GaussianBlur(260)))

    def place(img, x, y, radius):
        shadow = Image.new("L", (w, h), 0)
        ImageDraw.Draw(shadow).rounded_rectangle([x, y + 16, x + img.width, y + img.height + 16], radius, fill=190)
        card.paste((0, 0, 0), (0, 0), shadow.filter(ImageFilter.GaussianBlur(36)))
        card.paste(img, (x, y), rounded(img, radius))
        ImageDraw.Draw(card).rounded_rectangle([x - 2, y - 2, x + img.width + 1, y + img.height + 1], radius, outline=(70, 110, 170), width=3)

    place(Image.open(stills / "fullscreen-1.png").convert("RGB").resize((1740, 979), Image.LANCZOS), 1180, 100, 24)
    tray = Image.open(stills / "tray.png").convert("RGB").crop(TRAY)
    place(tray.resize((470, round(tray.height * 470 / tray.width)), Image.LANCZOS), 2010, 640, 20)

    draw = ImageDraw.Draw(card)
    icon = Image.open(ASSETS / "app_icon.png").convert("RGBA").resize((150, 150), Image.LANCZOS)
    card.paste(icon, (110, 150), icon)
    draw.text((292, 225), "Tray", font=font(98, True), fill=(240, 245, 252), anchor="lm")
    draw.text((292 + draw.textlength("Tray", font=font(98, True)), 225), "Trigger", font=font(98, True), fill=(80, 150, 255), anchor="lm")
    for n, (text, color) in enumerate([("Launch from the tray.", (240, 245, 252)), ("Let Windows adapt", (99, 179, 255)), ("to the game.", (99, 179, 255))]):
        draw.text((110, 410 + n * 112), text, font=font(92, True), fill=color)
    for n, text in enumerate(["Ten stores in one menu. Each game gets its", "own HDR, CPU cores, power plan and DLSS.", "Quit, and those settings go back."]):
        draw.text((110, 800 + n * 62), text, font=font(44), fill=(184, 200, 222))
    draw.text((110, 1060), "Free and open source  ·  Windows 10 / 11", font=font(40, True), fill=(110, 168, 255))
    card.resize((1280, 640), Image.LANCZOS).save(ASSETS / "social-preview.png", optimize=True)
    print(f"{'social-preview.png':28} 1280x640  {(ASSETS / 'social-preview.png').stat().st_size / 1000:.0f} KB")


# The tray menu down to its favorites: all of it would be taller than the library it lies over.
TRAY = (0, 0, 550, 655)


def main(stills: Path):
    crop(stills / "library-showcase.png", None, "library-showcase.jpg")
    crop(stills / "library-posters.png", None, "library-posters.jpg")
    crop(stills / "tray.png", TRAY, "tray-menu.png")
    crop(stills / "details-overview.png", (14, 12, 1835, 2479), "game-details-overview.jpg")
    crop(stills / "details-media.png", (14, 12, 1835, 1681), "game-details-media.jpg")
    crop(stills / "details-notes.png", (14, 12, 1835, 1490), "game-details-notes.jpg")
    crop(stills / "smart-search.png", (886, 18, 1902, 1062), "smart-search.png")
    crop(stills / "play-stats.png", (98, 0, 1920, 1036), "play-stats.jpg")
    crop(stills / "play-stats-habits.png", (124, 504, 1874, 932), "play-stats-habits.png")
    for name, dest in (("fullscreen-4", "fullscreen"), ("fullscreen-details", "fullscreen-details"), ("fullscreen-apps", "fullscreen-apps")):
        crop(stills / f"{name}.png", None, f"{dest}.jpg")
    crop(stills / "crop.png", None, "closeup-crop.png")
    crop(stills / "card-launch.png", None, "closeup-launcher.png")
    crop(stills / "card-profile.png", None, "closeup-profile.png")
    crop(stills / "card-cores.png", (0, 0, 1088, 384), "closeup-cores.png")
    crop(stills / "card-cores.png", (0, 388, 1088, 570), "closeup-hdr.png")
    crop(stills / "card-stutter.png", None, "closeup-stutter.png")
    crop(stills / "card-gaming.png", None, "closeup-gaming.png")
    crop(stills / "activity.png", (156, 572, 1850, 958), "closeup-played.png")
    crop(stills / "tools.png", (120, 128, 1904, 890), "closeup-tools.png")
    if (stills / "theme.png").exists():  # taken on its own (see above); the page keeps the one it has otherwise
        crop(stills / "theme.png", (9, 0, 1998, 1149), "theming-editor.png")
    social_preview(stills)


if __name__ == "__main__":
    main(Path(sys.argv[1]))
