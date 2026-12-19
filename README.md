# LMD Freestyler

Flips, 360s and tricks in the air, and manuals on the ground, in Lonely Mountains: Downhill.

![A backflip, a superman 360 and a flip off three drops on Sierra Rivera, then a wheelie to a stop](docs/demo.avif)

Pull a manual down the trail, flip off a drop, throw a tabletop on the way down. Land it straight, or you're on the ground.

<br>

## Controls

| | Xbox controller | Keyboard |
|:---|:---|:---|
| Manual / nose press | Hold LB, left stick ↓ / ↑ | Hold U, K / I |
| Backflip / frontflip | Left stick ↓ / ↑ in the air | K / I |
| Corked flip | Left stick diagonally in the air | I or K with J or L |
| Fast 360 | Right stick (any trick) and left stick ← / → in the air | T, F, G or H with J / L |
| Trick | Right stick | T, F, G, H |
| Carry a manual into the air | Keep holding LB over the lip | Keep holding U |
| Jump | Hold RB, let go | Hold O, let go |
| Freestyler on / off | | F8 |

- A flip or 360 keeps turning when you let go of the stick: push the other way to slow it down. Turn Spin Assist off and it turns only while you hold the stick, and stops when you let go. Let go of a corked flip early and it becomes a whip.
- A manual needs speed or pedalling: a stopped bike won't lift.
- The jump only works in [LMD Custom Rides](https://github.com/visual-gh/LMD-Custom-Rides). See [Fair play](#fair-play).
- Keep the game's default steering. Its absolute steering option reads the left stick's up and down too.
- Controllers are read through XInput: Xbox controllers as they are, others through Steam Input.

<br>

## Tricks

<table>
<tr><th width="50%">↑ Superman</th><th width="50%">↓ No-Hander</th></tr>
<tr>
<td><img src="docs/trick-superman.jpg" alt="A Superman: off the seat, legs trailing"></td>
<td><img src="docs/trick-no-hander.jpg" alt="A No-Hander: both hands off the bars"></td>
</tr>
<tr><th>← Tabletop</th><th>→ Tabletop</th></tr>
<tr>
<td><img src="docs/trick-tabletop-left.jpg" alt="A tabletop to the left"></td>
<td><img src="docs/trick-tabletop-right.jpg" alt="A tabletop to the right"></td>
</tr>
</table>

| Right stick | Keys | Trick | |
|:---:|:---:|:---|:---|
| ← → | F, H | **Tabletop** | The bike laid flat to that side, flatter the longer you hold |
| ↑ | T | **Superman** | Off the seat with your legs trailing, and the bike spins faster |
| ↓ | G | **No-Hander** | Hands off the bars |

Hold a trick from the ground and it fires at take-off. Let go before you land: a trick still held at touchdown is a crash.

<br>

## Landing

Land more than 75° off the slope, or on the rider, and you crash. Closer than that, the bike settles onto its wheels and you ride on.

Hold LB as you touch down between 5° and 40° nose up, or 5° and 15° nose down, and you ride away in a manual or a nose press.

<br>

## Fair play

You can ride Freestyler anywhere: the game's own runs, the Daily Rides and LMD Custom Rides. Three things keep it fair.

- **It doesn't change the game's physics.** The game still moves the bike, with its own speed, grip and gravity. Freestyler only turns it, around the wheel that stays down on the ground and freely in the air, and hands that pose back to the game on every physics step. The bike you see is the bike the game rides, so a manual rides as if both wheels were down and no trick makes you faster.
- **The jump stays in custom rides.** It's the one push Freestyler adds, and on the game's own runs it could open lines the trails weren't built for. Anywhere else, RB and O do nothing.
- **The rules are the same for everyone.** The landing limit, the spin rates and how hard a lean lifts aren't settings, so a flip looks the same in everyone's clips.

<br>

## Bikes

The bars in the bike menu set how each bike rides: **Agility** how fast it spins, **Stability** how slowly it starts and stops spinning, **Jumping** how high it pops. The game's Better Flying Control modifier spins every bike up to 1.5 times faster.

<details>
<summary>Bike by bike</summary>

| Bike | Top spin | Spin-up | Jump |
|:---|---:|---:|---:|
| Super Bike | 260°/s | 0.43 s | 0.80 m |
| Boar | 260°/s | 0.40 s | 0.65 m |
| Trailblazer | 242°/s | 0.43 s | 0.73 m |
| Geronimo | 242°/s | 0.43 s | 0.80 m |
| Pacebreaker | 223°/s | 0.47 s | 0.43 m |
| Grasshopper | 205°/s | 0.50 s | 0.50 m |
| Javelin | 168°/s | 0.53 s | 0.35 m |

</details>

<br>

## Settings

The settings are in `UserData\LMDFreestyler.cfg` in the game folder, each one explained there. F11 reloads the file while you ride.

| Setting | Default | |
|:---|:---|:---|
| Spin Assist (`SpinAssist`) | On | A flip or 360 keeps turning when you let go of the stick. Off, the bike turns only while you hold it |
| Crash on Held Trick (`StyleBailOnLanding`) | On | A trick still held at touchdown is a crash |
| Stick Dead Zone (`Deadzone`) | 0.2 | How much stick travel is ignored |
| Crash Details (`CrashDetails`) | Off | Logs every crash in full, for reporting one that felt unfair |

<br>

## Install

On Windows:

1. Open the game folder: in Steam, right-click the game → Manage → Browse local files.
2. Download `MelonLoader.x64.zip` (0.7) from [MelonLoader's releases](https://github.com/LavaGang/MelonLoader/releases) and extract it there. Take the zip, not the installer: the installer can pick the wrong build for this game.
3. Download `LMD-Freestyler.dll` from this mod's [releases page](https://github.com/visual-gh/LMD-Freestyler/releases/latest) and put it in the `Mods` folder there (make the folder if there isn't one yet). If an older `LMDFreestyler.dll` is there, delete it.
4. Start the game. The first start takes a few minutes while MelonLoader sets itself up.

MelonLoader runs on .NET 6. If the mods don't load, install the [.NET 6 Runtime](https://dotnet.microsoft.com/download/dotnet/6.0) (x64). To remove the mod, delete `Mods\LMD-Freestyler.dll`: your settings stay in `UserData`.

<br>

## If something's wrong

- Every crash is logged with its reason in `MelonLoader\Latest.log`, on lines starting with `[LMD_Freestyler]`. If one felt unfair, switch on Crash Details and ride until it happens again: the log line and the file it saves in `UserData\LMDFreestyler-crashes` show what happened. Attach both to an [issue](https://github.com/visual-gh/LMD-Freestyler/issues).
- If the game hangs when you quit, add `--quitfix` to its launch options in Steam.

<br>

## Building

You need the game with MelonLoader (started once) and a .NET SDK 6 or newer. `.\build.ps1` builds the mod and puts `LMD-Freestyler.dll` in `dist\`. Add `-Install` to copy it into the game's `Mods` folder too.

<br>

## Credits

- **Megagon Industries** for Lonely Mountains: Downhill.
- **LavaGang** for [MelonLoader](https://github.com/LavaGang/MelonLoader).

<br>

## License

MIT, see [LICENSE](LICENSE). Not affiliated with Megagon Industries.
