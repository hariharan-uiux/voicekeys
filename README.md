# VoiceKeys

<img src="icon-256.png" width="72" alt="VoiceKeys icon">

An 80 KB Windows tray app that listens for a few spoken commands and sends the
media keys for you. No cloud, no Python, no Electron, no model download.

Built on the speech engine that already ships with Windows (.NET Framework
4.8), so the app itself is tiny and works offline.

## Run it

1. Put `VoiceKeys.exe` in a folder you will keep (for example
   `C:\Users\<you>\Apps\VoiceKeys\`). Do not run it from the Downloads folder
   if you want it to start with Windows.
2. Double-click it. A purple microphone icon appears in the tray.
3. The first time, Windows may show a SmartScreen warning because the file is
   not code-signed: **More info -> Run anyway**.
4. Allow microphone access if Windows asks.

Say **"computer next"**, **"computer pause"**, **"computer louder"**.

## Commands

| Say | Does |
|---|---|
| computer play / pause / resume | Play or pause |
| computer next / skip | Next track |
| computer previous | Previous track |
| computer stop music | Stop |
| computer volume up / louder | Volume + |
| computer volume down / quieter | Volume - |
| computer mute / unmute | Mute toggle |

Anything else you want to say goes in `commands.txt`; see
[Add your own commands](#add-your-own-commands).

The commands send the standard Windows media keys, so they control whatever is
playing: Spotify, YouTube in a browser, VLC, Media Player.

## Tray menu

- **Listening** - pause or resume listening (double-click the icon does the same).
- **Require "computer"** - on by default. Turn it off to say bare commands like
  "next". Leaving it on prevents the TV or a conversation from skipping songs.
- **Set wake word...** - change the phrase (default `computer`).
- **Voice orb** - show or hide the animated voice orb.
- **Beep on command** - a short tone when a command is accepted.
- **Start with Windows** - adds the app to your user startup (no admin needed).
- **Command panel** - the dark command HUD shown below, with live status.
- **Exit**.

## If it does not hear you

1. **Microphone privacy**: Settings -> Privacy & security -> Microphone ->
   enable *Microphone access* and *Let desktop apps access your microphone*.
2. **Speech language**: Settings -> Time & Language -> Language & region ->
   your language -> Language options -> install **Speech**. VoiceKeys needs the
   English speech recognizer; the tray balloon warns if Windows picked another
   language.
3. **Wrong microphone**: Settings -> System -> Sound -> Input, pick the mic you
   actually use, and set it as default.
4. Speak one command at a time, at normal speed, within about a metre of the
   mic. A headset mic is much more reliable than a laptop mic in a noisy room.

## Command panel

The tray menu opens one small borderless window, drawn in the same dark
technical grid as our other desktop apps: 1px hairlines, zero radius,
monospace telemetry. It lists every phrase, its aliases and the media key it
sends, and shows live state for the microphone, the wake-word gate, the loaded
speech engine and the last phrase heard with its confidence.

<img src="docs/voicekeys-command-panel.png" alt="VoiceKeys command panel" width="780">

The tray menu itself uses the same tokens: dark surface, emerald check squares,
monospace labels, flat hover.

<img src="docs/voicekeys-tray-menu.png" alt="VoiceKeys tray menu" width="248">

Nothing is fetched at runtime. The panel only reads state the app already keeps
in memory.

## Voice orb

A Siri-style globe of colour floats in the bottom-right corner the moment it
hears the wake word, so you can see it listening without looking for a window.
There is no tile, frame or border: the window behind it is fully transparent and
painted per pixel through `UpdateLayeredWindow`, so only the globe and two lines
of text ever appear. It is click-through and never takes focus.

| State | Globe | Caption |
| :--- | :--- | :--- |
| LISTENING | emerald / cyan / indigo, breathing | SAY A COMMAND |
| SPEAKING | emerald / cyan, swelling with your voice | - |
| PROCESSING | amber / ember, spinning while the key is sent | the command it heard |
| COMMAND SENT | luminous mint | COMMAND SENT |
| NOT RECOGNIZED | rose | TRY AGAIN |

The globe is a 112 x 112 field of four drifting colour wells warped by a slow
sine field, resampled to a 208 px globe with a soft halo; each pixel carries its
own alpha, so the edge stays soft against any wallpaper. It swells with the
microphone itself: `winmm` waveIn captures 100 ms blocks and the root-mean-square
level drives the amplitude, the swirl speed and the saturation. Capture only
runs while the orb is on screen. If the device cannot be opened, the orb keeps
animating on its own envelope and no error is shown. The text is drawn with a
1 px dark outline so it stays readable on a light desktop too. Turn it off with
**Voice orb** in the tray menu.

<img src="docs/voicekeys-orb.png" alt="Voice orb states and the wake word editor" width="820">

## Wake word

The phrase before a command defaults to **computer**. To change it: tray menu
-> **Set wake word...**, type a short lowercase phrase such as `hey computer`,
save. The grammar rebuilds immediately, so the next command uses the new word;
the setting is kept in `HKCU\Software\VoiceKeys` and survives restarts.

Pick a common English word or two. The Windows recogniser only hears words in
its own lexicon, so an invented name will be recognised poorly; `computer`,
`jarvis`, `assistant` or `hey computer` all work.

## Add your own commands

`commands.txt` sits next to `VoiceKeys.exe`. One command per line, in the form
`phrases => action`:

```text
open youtube   => url:https://www.youtube.com
open notepad   => app:notepad.exe
lock screen    => app:rundll32.exe user32.dll,LockWorkStation
lock pc | lock screen => key:win+l
skip           => media:next
```

Rules:

- Phrases before `=>` are lowercase words; separate aliases with `|`.
- The wake word still applies, so `"computer open youtube"` fires it. Turn
  `Require "computer"` off for bare phrases.
- Blank lines and lines starting with `#` are ignored. A line with an unknown
  action or key is skipped, so a typo cannot break the rest of the file.
- After editing, choose **Reload commands** in the tray menu (or restart the
  app). New phrases show up at the bottom of the command panel, numbered from
  08, and the panel grows to fit, up to 12 rows.

| Action | What it does | Examples |
| :--- | :--- | :--- |
| `media:` | Sends a media key | `media:playpause`, `media:next`, `media:prev`, `media:stop` |
| `key:` | Presses a key combination | `key:win+d`, `key:ctrl+shift+esc`, `key:alt+tab` |
| `url:` | Opens a link in the default browser | `url:https://music.youtube.com` |
| `app:` | Starts a program, optional arguments | `app:notepad.exe`, `app:rundll32.exe user32.dll,LockWorkStation` |

Keys you can name after `key:` and as the last part of a combination: `a`-`z`,
`0`-`9`, `f1`-`f24`, `space`, `enter`, `tab`, `esc`, `backspace`, `delete`,
`insert`, `home`, `end`, `pageup`, `pagedown`, `left`, `up`, `right`, `down`,
`printscreen`. Modifiers: `win`, `ctrl`, `shift`, `alt`.

The panel reads the file when the app starts and when you pick **Reload
commands**; nothing is downloaded and no other file is touched.

## Rebuild from source

No Visual Studio needed on Windows. `build.bat` uses the C# compiler that ships
with .NET Framework:

```bat
build.bat
```

Or with the .NET SDK:

```bat
dotnet build -c Release
```

Output: `bin\Release\net48\VoiceKeys.exe`.

## Why so small

| Approach | Download | RAM | Offline |
|---|---|---|---|
| **VoiceKeys (this)** | **80 KB** | ~25-40 MB | yes |
| Python + Vosk small model | ~60 MB + 40 MB model | ~120 MB | yes |
| Electron + Whisper | 150 MB+ | 300 MB+ | yes |
| Cloud speech API | small | small | no |

## Privacy

Audio is processed by the local Windows speech recognizer. Nothing is uploaded.
The app has no network code at all.

## Limits

- English command phrases only.
- One command at a time; no continuous dictation.
- It sends media keys, so it controls the **currently active** player, not a
  specific app.
- Windows' built-in recognizer is less accurate than Whisper for strong accents
  or noisy rooms. If that is a problem, the next step is Vosk with a small
  English model, at the cost of ~100 MB.

## Files

- `VoiceKeys.exe` - the app (80 KB).
- `Program.cs` - tray app, speech engine, commands, C# 5 compatible.
- `Ui.cs` - Monolith Technical Grid theme, command panel and tray menu renderer.
- `Actions.cs` - reads `commands.txt` and runs url / app / key / media actions.
- `VoiceOrb.cs` - voice orb, microphone level capture and wake word editor.
- `commands.txt` - your own phrases, with a few examples.
- `VoiceKeys.csproj` - SDK-style project targeting .NET Framework 4.8.
- `app.ico` - tray/exe icon.
- `build.bat` - one-command build with the built-in Windows compiler.
- `docs/` - reference screenshots of the panel, tray menu and orb.
