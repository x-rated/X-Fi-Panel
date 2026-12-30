# X-Fi Panel

A small, portable, pure 64-bit control panel for the **Creative Sound Blaster X-Fi Titanium HD (SB1270)**.
It replaces the THX TruStudio Pro page of Creative's 32-bit control panel.

<img width="1044" height="1342" alt="image" src="https://github.com/user-attachments/assets/5a12a9d8-f58a-469d-a623-8f81e40d9f5a" />


## Features

- Modes: Entertainment, Game, Audio Creation
- Output: Headphones or Speakers 2/2.1
- Surround, Crystalizer, Speaker, Smart Volume and Dialog Plus, each with an on/off switch and a level slider
- "All effects off" button
- Windows 11 (WinUI 3) look: Mica, tall title bar, light and dark theme, system accent color
- Full mouse and keyboard control (Tab, arrows, Space; the mouse wheel moves a slider)
- Sharp on high-DPI and mixed-DPI displays
- Single `.exe`, no installer, no background service, no WOW64 dependency
- Does not need Creative's control panel or any Creative software besides the driver package

## Requirements

- Windows 11 26H2 or newer
- Sound Blaster X-Fi Titanium HD with Creative's driver **6.0.300.2022** installed (Windows Update also provides it)

Tested only on the SB1270 with the driver version above. Other X-Fi cards or driver versions are **not tested**.

## Usage

Download the latest release, unzip it anywhere and run `XfiPanel.exe`.

- Effects are applied to every active playback device that has Creative's audio filter attached.
- Mode switching talks to the driver directly and uses the factory mixer states from the installed driver package.
- To use your own mixer state for a mode, put `ent.rfx`, `game.rfx` or `creation.rfx` next to the program.
- `XfiPanel.exe --demo` shows the window without touching the card.

## Warning

Mode switching relies on **undocumented driver interfaces** found by observing the driver's behaviour.
It works on the tested setup, but use it at your own risk. If the sound stops after a switch, restart the computer.

## Building

Run `build.cmd`. It uses the C# compiler included in Windows, so nothing needs to be installed.
The result is `bin\XfiPanel.exe`. GitHub Actions builds every push, and a tag such as `0.2.0` creates a release.

## Disclaimer

This is an unofficial project, not affiliated with or endorsed by Creative Technology Ltd or THX Ltd.
Sound Blaster, X-Fi, THX and TruStudio are trademarks of their respective owners.
No Creative drivers, libraries or data files are included.

## License

[MIT](LICENSE)
