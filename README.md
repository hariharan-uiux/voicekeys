# VoiceKeys

<img src="icon-256.png" width="72" alt="VoiceKeys icon">

A 44 KB Windows tray app that listens for a few spoken commands and sends the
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

The commands send the standard Windows media keys, so they control whatever is
playing: Spotify, YouTube in a browser, VLC, Media Player.

## Tray menu

- **Listening** - pause or resume listening (double-click the icon does the same).
- **Require "computer"** - on by default. Turn it off to say bare commands like
  "next". Leaving it on prevents the TV or a conversation from skipping songs.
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
| **VoiceKeys (this)** | **44 KB** | ~25-40 MB | yes |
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

- `VoiceKeys.exe` - the app (44 KB).
- `Program.cs` - tray app, speech engine, commands, C# 5 compatible.
- `Ui.cs` - Monolith Technical Grid theme, command panel and tray menu renderer.
- `VoiceKeys.csproj` - SDK-style project targeting .NET Framework 4.8.
- `app.ico` - tray/exe icon.
- `build.bat` - one-command build with the built-in Windows compiler.
- `docs/` - reference screenshots of the panel and tray menu.
