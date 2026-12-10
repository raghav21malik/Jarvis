# Jarvis for Windows 11

Say **“Jarvis, open YouTube on Chrome”** to launch YouTube, or **“Jarvis, open a chat on WhatsApp”** and wait for Jarvis to ask who you mean. Jarvis runs in your notification area and starts at sign-in. Speech recognition and spoken prompts use the Windows desktop speech engine locally. Opening websites and using WhatsApp requires their normal network access.

## Install

1. On Windows 11, set your default microphone under **Settings → System → Sound → Input**. Under **Privacy & security → Microphone**, enable microphone access and access for desktop apps.
2. Under **Time & language → Language & region**, open the language options for an English language and install **Speech** or **Basic speech recognition** if offered. The assistant needs an installed English desktop recognizer. Install Google Chrome for website commands and WhatsApp Desktop for chat commands. Open WhatsApp and link your account.
3. Download this repository using **Code → Download ZIP**, extract it, and double-click **Install.cmd**. The installer uses Windows PowerShell 5.1 and the Windows .NET Framework compiler. It installs for your Windows account without administrator access. The launcher sets the execution policy for its own PowerShell process.
4. Find Jarvis under the taskbar's hidden icons. Say **“Jarvis, open calculator.”** You can also say **“Jarvis”**, listen for the short Windows chime, then say **“open calculator.”**

## What you can say

| Say | What happens |
| --- | --- |
| Jarvis, open Chrome | Launches Google Chrome. |
| Jarvis, open GitHub on Chrome | Opens the configured URL in Chrome. Gmail and YouTube are included too. |
| Jarvis, open that website on Chrome | Asks “Which website?” Answer with a configured name, such as “GitHub.” |
| Jarvis, open WhatsApp | Opens the desktop app through its registered WhatsApp link. |
| Jarvis, open Mom on WhatsApp | Opens the conversation for Mom's configured number. Add the contact first. |
| Jarvis, open that specific chat on WhatsApp | Asks “Which contact?” Answer with a configured name. |
| Jarvis, open downloads / settings / calculator / notepad | Say one of these commands to open that Windows tool. |

You can also say **“Hey Jarvis, launch Chrome”**, **“Jarvis, can you go to YouTube”**, or **“Jarvis, please open chat with Mom”** (after adding Mom). Website names work with “open” or “go to,” and app names work with “open,” “launch,” or “start.” For the quickest response, say the wake word and command together in one phrase. If you say “Jarvis” alone, the assistant is ready for your command as soon as the chime starts. For website and contact questions, answer after the spoken prompt finishes. Follow-ups wait 12 seconds and also accept **“cancel.”** “That website” and “that specific chat” trigger a question. Jarvis uses your spoken alias to identify the destination. The current command set covers the table above. Chat shortcuts support individual phone-number conversations and leave composing and sending messages to you.

## Add websites and chats

Right-click the Jarvis tray icon and choose **Edit sites and contacts**. This opens your local configuration at `%LOCALAPPDATA%\JarvisWindows\config.xml`. Insert entries inside the existing sections, save, choose **Exit**, then run `%LOCALAPPDATA%\JarvisWindows\Jarvis.exe` from **Win + R**.

```xml
<jarvis>
  <sites>
    <site name="school portal" url="https://portal.example.org/" />
  </sites>
  <contacts>
    <contact name="Mom" number="15550101234" />
  </contacts>
</jarvis>
```

Replace the example number with the contact's actual international number including the country code, using digits only. Use distinctive spoken names, unique within each section. Use HTTP or HTTPS URLs and write an ampersand as `&amp;` inside XML. Your local configuration is preserved when you reinstall. Keep contact details out of GitHub.

## Daily use and maintenance

- Right-click the tray icon for **Pause listening**, **Resume listening**, or **Exit**. Jarvis listens for its name while your Windows session is running and listening is enabled.
- To update, rerun **Install.cmd** from the newly extracted source. The installer closes the running copy of Jarvis before replacing it and launches the updated app. To install without automatic startup, run `.\install.ps1 -NoStartup` in Windows PowerShell. Add `-NoLaunch` to build without starting the listener.
- To uninstall, exit Jarvis, open `shell:startup` from **Win + R**, delete **Jarvis Voice Assistant**, and delete `%LOCALAPPDATA%\JarvisWindows`. Back up your configuration first if you want to keep it.

## Troubleshooting and verification

- **No response:** Check the tray menu, test your default input in Sound settings, and try “Jarvis, open calculator” in a quiet room. If Windows reports no recognizer, run the following in Windows PowerShell to list desktop speech recognizers.

  ```powershell
  Add-Type -AssemblyName System.Speech
  [System.Speech.Recognition.SpeechRecognitionEngine]::InstalledRecognizers() | Select-Object Name, Culture
  ```
- **WhatsApp fails to open:** Try `whatsapp://` from **Win + R**. If Windows asks for an app, install or repair WhatsApp Desktop and check the link association under **Settings → Apps → Default apps**. For an incorrect chat, verify the country code and number.
- **Configuration error:** Check XML syntax and duplicate names. Restore a copy of `config.example.xml` as your local `config.xml` to try the defaults again.
- **Build checks:** The Windows GitHub Actions workflow compiles the executable and checks valid and invalid configurations. To test the interactive features on your laptop, try a direct command, a two-turn website request, opening a configured chat, pausing and resuming, and signing out and back in to verify automatic startup.

## Extend Jarvis

In `Jarvis.cs`, the `Commands` constructor registers spoken phrases and their desktop actions. Adding a fixed command there makes it available after the wake word and in the two-turn command list. The `Assistant` class manages the microphone, prompt timeout and tray controls. Rebuild with **Install.cmd** after editing the source. No API key or external AI plugin is required.
