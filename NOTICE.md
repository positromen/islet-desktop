# Third-party notices

Islet's own code is under the [MIT License](LICENSE). These parts keep their own licences.

## Bundled with Islet
| Part | Licence | Where |
|---|---|---|
| Baloo 2 font | SIL Open Font License 1.1 | `src/Islet.App/Assets/Fonts/OFL.txt` |
| Islet icon font (built from Material Symbols) | Apache 2.0 | `src/Islet.App/Assets/Fonts/IsletIcons-LICENSE.txt`, `IsletIcons-NOTICE.txt` |
| Shin-chan pet sprites | **Not covered by the MIT License.** Fan art of a copyrighted character, for the maintainer's personal use only. | `src/Islet.App/Assets/Pets/shinchan*` (to be removed before a public release; Pip, the vector pet, is Islet's own) |

## NuGet packages
Restored at build time, each under its own licence: WPF-UI (MIT), CommunityToolkit.Mvvm (MIT),
H.NotifyIcon (MIT), Microsoft.Extensions.* and Microsoft.Data.Sqlite (MIT), Serilog (Apache 2.0),
QRCoder (MIT), Magick.NET (Apache 2.0), Velopack (MIT), LibreHardwareMonitorLib (MPL 2.0, used only by
the optional sensor helper), and the test libraries xUnit, Shouldly and NSubstitute.

## Downloaded on request
FFmpeg is not bundled. When you first convert audio or video, Islet asks to download the FFmpeg
"essentials" build from gyan.dev (GPL) and checks it against a pinned SHA-256 before use.
