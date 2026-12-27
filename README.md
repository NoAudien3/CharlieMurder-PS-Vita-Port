# Charlie Murder — PS Vita port

A native PlayStation Vita port of **Charlie Murder** (Ska Studios), running the PC version's own
.NET/XNA code through FNA on a statically compiled Mono runtime, with vitaGL for graphics.

**This repository contains no game files.** No executable, no `Content/` data, no audio and no art from
the game are included or will be accepted. You need your own copy of Charlie Murder (Steam). The build
reads `CharlieMurder.exe` from that copy and patches it locally, and the game's data is copied from it to
your Vita. Don't upload or share the built VPK or the data folder: they contain the game.

## What the port does

- Runs at the Vita's native 960x544 (tested on a PCH-2000). Targets 60 fps; level 1 averages about 55 fps,
  with dips in heavy combat (the GPU is the limit there).
- PlayStation button prompts, including the painted buttons on the hell-level sign.
- LT/RT (and L3/R3) on the front or back touch surface, switchable in the settings menu.
- Vita-to-Vita co-op over local Wi-Fi and over the internet (UPnP / NAT-PMP / STUN, UDP 27886).
- In-game achievements with pop-ups and a list in the main menu.
- Loading tuned for the memory card: background prefetch and decompression on spare cores, half-size
  textures where it doesn't show, a background-loaded sound bank and a non-blocking log.

## Layout

| Folder | What it is |
|---|---|
| `vita/` | The Vita host program (`host.c`: memory setup, Mono embedding, threads, logging, diagnostics), the LAN/internet transport (`cmlan.c`) and the build script (`build.sh`). |
| `addons/CMAddons/` | Managed add-on that the patched game calls into each frame (achievement pop-ups and list, and other in-game additions). |
| `addons/FNA.Steamworks.Offline/` | Offline replacement for FNA.Steamworks: networking over `cmlan`, achievements, no Steam. |
| `patches/` | Changes to the libraries the port is built on (see below). |
| `tools/cmpatch/` | Cecil patcher that applies the port's changes to your `CharlieMurder.exe` at build time. |
| `tools/cmthread/` | Generator for FNA3D's render-thread command recorder (`FNA3D_CMThread.c`). |
| `tools/signfix/` | Repaints the Xbox buttons on the hell-level sign texture as PlayStation buttons (works on your own `hell.xnb`). |
| `tools/*` | Analysis tools used during the port (IL dumps, P/Invoke scan, XNB inspection, LAN tests). |
| `scripts/vita-test/` | Test scripts that drive a Vita over vita-agent-use (launch, input, screenshots, frame bursts, fps statistics, boot timing). |

## Patches

Each patch is a `git diff` against the upstream commit listed, and applies with `git apply`:

| Patch | Upstream | Base commit |
|---|---|---|
| `FNA.diff` | [FNA-XNA/FNA](https://github.com/FNA-XNA/FNA) | `ee5f78d` |
| `FNA-SDL2-CS.diff` | FNA's `lib/SDL2-CS` submodule | `1eb20e5` |
| `FNA3D.diff` | [FNA-XNA/FNA3D](https://github.com/FNA-XNA/FNA3D) | `05bf025` |
| `FNA3D-MojoShader.diff` | FNA3D's `MojoShader` submodule ([icculus/mojoshader](https://github.com/icculus/mojoshader)) | `d4b40d8` |
| `vitaGL.diff` | [Rinnegatamante/vitaGL](https://github.com/Rinnegatamante/vitaGL) | `a226645` |
| `SDL.diff` | [libsdl-org/SDL](https://github.com/libsdl-org/SDL) (SDL3) | `8cf35e7` |
| `FAudio.diff` | [FNA-XNA/FAudio](https://github.com/FNA-XNA/FAudio) | `fc207d3` |
| `runtime.diff` | [dotnet/runtime](https://github.com/dotnet/runtime) (Mono, with the Shepherd Vita changes) | `1219a4212` |
| `shepherd.diff` | [waterdonkey2014/shepherd](https://github.com/waterdonkey2014/shepherd) | `5b31c5a` |

vitaGL is built with:

```
make HAVE_SHADER_CACHE=1 NO_DEBUG=1 HAVE_GLSL_SUPPORT=1 USE_SCRATCH_MEMORY=1 DEPTH_STENCIL_HACK=1 \
     SHARED_RENDERTARGETS=2 LOG_ERRORS=1 HAVE_VERTEX_LAYOUT_CACHE=1 CM_EXTRA=-DCM_VGL_LOG
```

## Building (Linux)

You need VitaSDK, the .NET 8 SDK, the Shepherd Mono fork built for the Vita (runtime and AOT cross
compiler, with `runtime.diff` applied) and the patched native libraries (FNA3D, MojoShader, FAudio, SDL3,
vitaGL) installed into a prefix.

1. Build FNA (`FNA.Core.csproj`), `addons/FNA.Steamworks.Offline` and `addons/CMAddons`.
   CMAddons references your own `CharlieMurder.exe`; set the path in `CMAddons.csproj`.
2. Build `tools/cmpatch` and `tools/pinvokes`.
3. Point `vita/build.sh` at your toolchain (`SW`, `PREFIX`) and your game (`GAME_EXE`), then run:

   ```
   CM_LLVM_NO_DIRECT=1 CM_LLVM_SET="CharlieMurder FNA System.Private.CoreLib" ./vita/build.sh
   ```

   It patches your `CharlieMurder.exe`, AOT-compiles the managed code, links the host and writes
   `vita/out/charlie-murder-vita.vpk`.

The paths in `build.sh` and the test scripts are those of the machine the port was developed on; adjust
them for yours.

## Installing on a Vita

Tested on a PCH-2000 on firmware 3.65 with homebrew enabled, the DMR plugin, CapUnlocker (fourth CPU core)
and PSVshell at 500 MHz.

1. Copy the game folder from **your** Steam installation to `ux0:data/cmport/game` (the folder containing
   `Content/`). To get PS buttons on the hell-level sign, run `tools/signfix` on your own `hell.xnb`.
2. Put an `env.txt` in `ux0:data/cmport` (runtime settings; see `scripts/vita-test/env-base.txt`).
3. Install the VPK with VitaShell and start it from the LiveArea.

## Runtime switches (`ux0:data/cmport/env.txt`)

A few of the switches, for diagnosis: `CM_RENDER_THREAD=0` (no render thread), `CM_TEX_MIGRATE=0` (no
texture migration to VRAM), `CM_PRELOAD=0` (no background sound-bank load), `CM_LOAD_STATS=1` (per-asset
load timings), `CM_SAMPLE_AT=n` (game-thread sampling profiler from second n), `CM_GPU_TIMELINE=1`
(GPU time per scene), `CM_TRACE=1` (frame tracer). `host.c` and the patches list the rest.

## License

The port's own code is under the MIT license (`LICENSE`). The patches in `patches/` are under the
licenses of the projects they change (Ms-PL for FNA, GPL v3 for vitaGL, zlib or MIT for the others);
see `licenses/README.md`. Charlie Murder itself isn't in this repository and isn't covered by any of them.

## Credits

Charlie Murder © Ska Studios. This is an unofficial fan port, not affiliated with or endorsed by
Ska Studios, Microsoft or Sony.

Built on FNA, FNA3D, FAudio and MojoShader (Ethan Lee and contributors), SDL, vitaGL (Rinnegatamante),
the .NET runtime / Mono, the Shepherd Vita Mono port, Mono.Cecil, VitaSDK and the Vita homebrew scene's
plugins. Each keeps its own license; the patches here are offered under the license of the project they
change.
