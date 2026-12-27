# Licenses

The port's own code (`vita/`, `addons/`, `tools/`, `scripts/`) is under the GNU GPL v3; see `LICENSE`
in the repository root. The exception is `tools/xnbinfo/LzxDecoder.cs`, under its own Ms-PL/LGPL license
(`tools/xnbinfo/lzxdecoder.LICENSE`). Charlie Murder itself is not part of this repository and is not
covered by any of these licenses.

## Licenses of the patched projects

Each patch in `patches/` modifies an upstream project and is offered under that project's license.
The full license texts are in this folder.

| Patch | Project | License | Text |
|---|---|---|---|
| `FNA.diff` | FNA | Microsoft Public License (Ms-PL); parts of FNA are also under the Mono.Xna MIT license and the LzxDecoder Ms-PL/LGPL license | `FNA-MsPL.txt`, `monoxna.txt`, `lzxdecoder.txt` |
| `FNA-SDL2-CS.diff` | SDL2# (FNA submodule) | zlib | `SDL2-CS-zlib.txt` |
| `FNA3D.diff` | FNA3D | zlib | `FNA3D-zlib.txt` |
| `FNA3D-MojoShader.diff` | MojoShader | zlib | `MojoShader-zlib.txt` |
| `vitaGL.diff` | vitaGL | GNU GPL v3 | `vitaGL-GPL-3.0.txt` |
| `SDL.diff` | SDL3 | zlib | `SDL-zlib.txt` |
| `FAudio.diff` | FAudio | zlib | `FAudio-zlib.txt` |
| `runtime.diff` | .NET runtime (Mono) | MIT | `dotnet-runtime-MIT.txt` |
| `shepherd.diff` | Shepherd | MIT | `shepherd-MIT.txt` |

## Note on built binaries

The Vita build links vitaGL (GPL v3) statically into `eboot.bin`. Anyone who distributes a built VPK
must therefore meet the GPL v3 for it, which isn't possible for a VPK that contains the game's own
proprietary program and data. Built VPKs are for personal use on your own Vita only.
