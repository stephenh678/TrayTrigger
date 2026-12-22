# Glossary

Short meanings of the gaming and Windows words used in TrayTrigger and its Help. A word with its own Help page is listed at the end with the page to read; the page starts with what it is.

## FPS and frame rate

FPS (frames per second) is how many pictures a game draws each second. More is smoother, up to what your display can show.

## Frame time

Frame time is how long one frame takes to draw, in milliseconds: 60 FPS is about 16.7 ms a frame. Even frame times feel smooth; a few long ones among short ones are felt as stutter, even when the average FPS is high.

## Stutter

Stutter is a hitch: the picture pauses for a moment and jumps on, from a frame that took much longer than the ones around it. Low FPS is the game being slow all the time; stutter is it being slow now and then. Stutter Check, on the System page, looks for common causes.

## Refresh rate (Hz)

The refresh rate is how many times per second your display shows a new picture: 60 Hz, 144 Hz, 240 Hz. A game running faster than it can't show the extra frames.

## Tearing and V-Sync

Tearing is a line across the picture where the top shows one frame and the bottom the next, because the game sent a new frame part way through the display's refresh. V-Sync stops it by making the game wait for the display, which adds a little delay. Variable refresh rate avoids it without the wait.

## G-SYNC, FreeSync and Adaptive-Sync

NVIDIA's, AMD's and the open standard's names for variable refresh rate (VRR): the display refreshes when the game's frame is ready, instead of at a fixed rate. See Variable Refresh Rate for Windowed Games.

## Exclusive fullscreen, borderless and windowed

Three ways a game can show: exclusive fullscreen takes the display over; borderless is a window with no edges the size of the screen; windowed is an ordinary window. Borderless makes switching away with Alt+Tab quick.

## SDR

SDR (Standard Dynamic Range) is the ordinary range of brightness and colour most games and displays use. HDR is the wider one.

## Upscaling and frame generation

Upscaling draws a game at a lower resolution and enlarges it to your screen's, for more FPS: NVIDIA DLSS, AMD FSR and Intel XeSS do it. Frame generation adds frames made between the real ones, so the game looks smoother than it is drawn.

## DirectX and Vulkan

The ways a game talks to the graphics card. Most Windows games use DirectX 11 or 12; some use Vulkan. A few Windows features, such as Auto HDR, work only with some of them.

## GPU and VRAM

The GPU is the graphics processor, on a graphics card or built into the processor. VRAM is the graphics card's own memory, for textures and frames; when a game needs more than there is, it stutters.

## Driver

A driver is the software that lets Windows use a piece of hardware. The graphics driver, from NVIDIA, AMD or Intel, matters most for games, and a new one can change how they run.

## Anti-cheat

Anti-cheat is software some online games run alongside them to stop cheating. Some of it blocks programs that change or hook into the game, and can stop the game starting.

## Launcher

A launcher is the store app a game comes from and starts through: Steam, the EA app, Epic Games, Ubisoft Connect, GOG Galaxy, Battle.net and others. TrayTrigger finds games in them and starts them through them.

## User Account Control (UAC)

The Windows prompt that asks you to allow a program to change something for the whole PC. TrayTrigger asks only for the changes that need it.

## SmartScreen

Windows' check on programs downloaded from the internet. It warns about one it doesn't know yet, or that isn't code-signed, such as TrayTrigger's installer: More info, then Run anyway, runs it.

## Words with their own Help page

- Auto HDR: Auto HDR.
- DLSS: NVIDIA DLSS Override.
- Fullscreen optimizations: Disable Fullscreen Optimization Compatibility Shims.
- Game Mode: Windows Game Mode.
- HAGS: Hardware-Accelerated GPU Scheduling (HAGS).
- HDR: Enable HDR (profile).
- Memory Integrity (Core Isolation): Core Isolation / Memory Integrity (HVCI).
- MMCSS: MMCSS "Games" Task Priority (profile).
- MPO: Disable Multiplane Overlay (MPO).
- Overlays: Overlays: keep one.
- Nagle's algorithm: Disable Nagle's Algorithm (TCP Send Delay).
- Power plan: "Ultimate Plan - TrayTrigger" Power Plan (always on).
- Resizable BAR: Resizable BAR for Games NVIDIA Hasn't Decided On (profile).
- Shader cache: Keep the DirectX Shader Cache.
- Timer resolution: System Timer Resolution.
- V-Cache: AMD V-Cache optimizer.
- Intel APO: Intel Application Optimization (APO).
- Variable refresh rate (VRR): Variable Refresh Rate for Windowed Games.
- XMP and EXPO: Memory speed: XMP and EXPO.
