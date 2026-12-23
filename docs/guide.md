# Aster guide

How everything works. New here? Start with the [README](../README.md).

[Install and set up](#install-and-set-up) · [Using the workspace](#using-the-workspace) · [Drawing, dragging and writing](#drawing-dragging-and-writing) · [Follow-ups](#follow-ups) · [Memory](#memory) · [Start with your voice](#start-with-your-voice) · [Jarvis mode](#jarvis-mode) · [Instant skills](#instant-skills) · [Microphone and approvals](#microphone-and-approvals) · [Commands](#commands) · [Long tasks](#long-tasks) · [Local commands](#local-commands) · [The built-in model](#the-built-in-model) · [Another vision server](#another-vision-server) · [Updates](#updates) · [Diagnostics](#diagnostics) · [Privacy and limits](#privacy-and-limits)

## Install and set up

Run **Aster-Setup-1.4.exe** from the [latest release](https://github.com/xilostef/aster/releases/latest). It installs for the current user into `%LOCALAPPDATA%\Programs\Aster`, without administrator rights. It adds a Start menu entry and an Apps & features entry. Uninstall from Apps & features. The model folder is kept. The interface needs the Microsoft Edge WebView2 Runtime, which Windows 11 includes. Installer options: `--target <folder>`, `--no-register` and `--quiet`.

**First start.** Aster shows your graphics card, the download size (about 20 GB) and the folder. Nothing is downloaded until you press **Set up Aster**. You can pause, close the window (the download goes on in the tray) or quit. After a restart, press **Continue**; finished parts are not downloaded again. Every part is checked against a fixed SHA-256 checksum. When the model answers, Aster offers a first task.

- **Not now** closes setup. Open it again under Settings → Model → **Set up**, or ask for a screen task.
- **I already have the model** lets you choose a folder from an earlier version. Complete files in it are kept.
- A folder that holds other files gets a subfolder called `Aster Models`.
- The parts come from GitHub, Hugging Face, PyPI and python.org. These sites see your IP address, as with any download. Setup needs no account and sends nothing else about you.
- Timers, sums, opening apps and the other instant skills work without the model.

## Using the workspace

- Write or speak a task. Enter runs it, Shift+Enter inserts a new line. Sending a new task cancels the previous one. Aster works against the last active desktop window on the primary screen.
- The mode selector at the bottom left of the composer offers Computer control and View only. View only routes questions through the vision model and rejects input operations in the native controller. Summarize screen uses this path. Use the control setting to require review for every action.
- The upper-right icons switch between a compact panel and the full window, pin the window, minimize, maximize and close. While Aster works, Pause holds further actions at a step boundary. Resume checks current conditions. F8 immediately cancels pending work. Already sent input cannot be recalled.
- The left rail starts a task, opens session history, recalls saved commands, lists shortcuts and opens settings. Ctrl+N, Ctrl+H, Ctrl+Shift+Space and Ctrl+, are available in the workspace.
- Up to 30 recent tasks and 110 events per task stay in session memory. Save a command with the star to keep it across launches. Saved commands are plain text in commands.json. Avoid saving sensitive text. Remove saved commands individually in the star tab. Preferences are in preferences.json. The .webview directory is a local browser profile. The UI uses embedded assets and has no external scripts.

Closing the window hides Aster to the notification area, where it keeps listening for the wake phrase. Quit from the tray menu or Settings → System. Turn off **Keep running in the tray** under Settings → Control to exit on close. **Start with Windows** in the same tab or the tray menu starts Aster hidden at sign-in. A crash writes `logs\crash.txt`. Aster restarts itself once and shows what happened.

## Drawing, dragging and writing

Ask for a picture (“open Paint and draw a house”) and Aster draws lines, boxes, circles and curves with the selected tool. It can also drag sliders, selections and objects inside a window, and type text of several lines. Longer text is pasted in one go, and your clipboard is put back afterwards. New lines never send a chat message. Dragging a file or list entry asks first. F8, or moving the mouse yourself, ends a stroke at once.

The compact panel shows the executed steps in a small box under the composer.

After a task the compact panel stays small, so the result is not covered. The expand button brings the full window back, and Settings → Control → **Stay small after a task** turns this off.

## Follow-ups

Aster remembers the last three screen tasks and their answers for 20 minutes, in memory only, so “now add a sun next to it” works. **New task** (Ctrl+N) forgets them.

## Memory

Say “remember that my project folder is D:\Work” and Aster still knows it after a restart. “What do you remember?”, “do you remember my project folder?”, “forget my project folder” and “forget everything” (asks first) work without the AI model. “Open my project folder” opens a remembered folder or https address at once.

Aster remembers only what you ask it to, never something it saw on the screen. A memory is used when your request shares a telling word with it, and the task shows which one. Settings → Memory lists up to 100 of them to read, edit or delete, and has the off switch. They are plain text in memory.json, updates keep them, and they go only to the built-in model. Aster refuses what looks like a password, card number or other secret, but it cannot recognise all of them. A memory never replaces an approval.

## Start with your voice

1. Say **“Hey Aster”**, then your instruction. You can pause for the tone or say it in one breath: “Hey Aster, open Calculator and multiply 17 by 26”. F9 starts a single command without the wake phrase.
2. Turn on **Jarvis** (switch at the bottom of the window, Settings → Voice, the tray menu, or say “turn on Jarvis mode”) and the phrases become **“Jarvis”** and **“Wake up, daddy’s home”**. See Jarvis mode below.
3. Silero voice activity detection notices when somebody starts speaking, and Whisper compares the first words with the phrase. In Jarvis mode openWakeWord also listens for “Hey Jarvis”. Speech recognition uses whisper.cpp large-v3-turbo on the GPU (about 1.2 GB VRAM, loaded when somebody speaks, released after 3 quiet minutes). The first phrase after a quiet period takes about a second longer. Nothing is recorded to disk. The wake phrase also works during a task: it interrupts the task and listens for a new instruction. Press **F8** or Stop to cancel.
4. Settings → Voice shows a live input level for the selected microphone, so you can check that the right device is picking you up. **Wake sensitivity** adjusts false triggers versus missed wakes. If the Whisper or wake files are missing, Aster falls back to Windows speech recognition with the same phrases.
5. Replies use the installed Northern English male Piper voice. It stays loaded while in use, so replies start in well under 0.1 s.

## Jarvis mode

With the switch on, Aster answers “Yes, sir?”, acknowledges tasks (“Right away, sir.”), ends every sentence with “sir” and words its answers like a dry British butler. “Wake up, daddy’s home” brings a welcome with the time and a system check. The switch is off by default.

## Instant skills

These work in both modes without the vision model, typed or spoken: “good morning”, “status report” (memory, disk, graphics card, battery, uptime), “set a timer for 10 minutes”, “remind me in an hour to call Mom”, “how much time is left”, “cancel the timer”, “set the volume to 40%”, “turn it up”, “mute”, “pause the music”, “next song”, “what's the date”. Also: “remind me at 5 pm to stretch”, “wake me up at 7 tomorrow”, “what is 15% of 80”, “convert 5 miles to km”, “minimize this window”, “snap this to the left”, “close this window”, “show the desktop”, “take a screenshot” (saved in Pictures, Screenshots), “lock the computer”, “do that again” and “what version are you”. Timers and reminders survive a restart: waiting ones, with their text, are kept in reminders.json. Aster must be running for them to go off. One that came due while it was closed is announced at the next start.

## Microphone and approvals

Use Settings → Voice → Microphone, choose the device, watch the level bar move while you speak, then Save changes. This affects both the wake phrase and F9. Windows default follows the system recording device.

Automatic mode runs routine actions directly and stops for consequential ones. Before each click, typing action or Enter, Aster reads the real control under the pointer through Windows UI Automation, not just the model's description. It asks before:
- sending, deleting, publishing, paying, purchasing, signing out, discarding changes or granting permissions;
- anything the model itself calls consequential;
- generic buttons such as OK, Yes or Continue, unless the dialog's own text is readable and harmless;
- any click or Enter on payment or checkout pages, and Enter in form fields other than search and address boxes;
- typing into password fields, or typing text that looks like a card number, ID number or access key;
- system, security and UAC prompts;
- changing a switch, choice or slider in Windows Settings, unless your own words ask for that change and name it.

A control without an accessible label does not need approval by itself. Aster then judges the model's description by the same rules. It looks through click-through overlays such as NVIDIA's to find the real control. Closing a window, undo and backspace run directly, and saving does when your instruction says to save.

The approval card shows the action, the window, the control and the dialog text it found. Approving allows that one input. These checks can still miss a consequence, so stay nearby and use F8 if a task drifts. To review everything, turn on **Review every action** under Settings → Control.

## Commands

Aster can use PowerShell to answer questions about files, disks, processes and the network, and to manage files. Ask normally ("How much space is left on C?"), or type `>` followed by a command to run exactly that command.

- Commands that only read information run directly. PowerShell's own parser checks every part against a read-only list.
- Every other command from the model is shown in full and waits for your approval. This includes anything that writes, deletes, installs, uses the network or may read passwords and keys.
- A command you type with `>` runs without that question. It is your own instruction.
- Commands that could wipe a disk or your user folder, weaken Windows protection or run downloaded code are refused. This list cannot catch everything, so read each command before you approve it.
- Commands stop after 60 seconds or with F8. They run without administrator rights unless Aster itself was restarted as administrator.

Turn this off under Settings → Control → **Run commands**.

## Long tasks

On the first turn the model writes a short plan of up to six steps. The task panel shows it as a checklist, with the model's current reasoning underneath. Each turn the model sees the goal, the plan and its progress, its own working notes (values and names it has found), and a structured history. Older steps are folded into per-window summaries ("Clicked “Next” ×4 in Settings, 2 without visible change") instead of being cut off, and the newest steps stay detailed. Failures and actions with no visible effect are flagged so the model changes approach rather than repeating itself. Aster stops after repeated failures, a detected loop, or seven steps without progress.

After each action Aster waits only until the screen settles, typically 0.3 to 1 s, instead of a fixed delay. It hides its own window only when the window would cover the target. The window is excluded from screen capture, so it does not flicker during tasks.

## Local commands

These run without a model and do not upload images. When review is needed, input actions show a local screen preview. Use typed input for exact punctuation or URLs.

| Request | Effect |
| --- | --- |
| Open Notepad, Calculator, Paint or File Explorer | Requests a Windows app launch |
| Open https://example.org | Opens an explicit HTTPS address in the default browser |
| Switch to Budget | Focuses a unique process main window with that title fragment |
| Type Hello there | Enters up to 1,000 characters on one line |
| Press Tab, Press address bar, Press find | Sends one supported key or shortcut |
| Click here, Scroll down, Scroll up | Uses the pointer position when parsed. Use F9 while pointing at your target |
| What time is it? | Speaks local time |

Supported key names include enter, escape, tab, shift tab, backspace, down, up, left, right, home, end, space, address bar, find, select all, new tab, undo, save and back. Local commands report dispatch. They do not infer whether a document was saved or a page loaded.

## The built-in model

Qwen3.5-27B Q4_K_M with an F16 vision projector runs through llama.cpp b13368 CUDA 12.4. The server listens privately on 127.0.0.1 port 18647 with a per-process API key. Next to the screenshot, the model gets a list of the buttons and fields in the window, with the names Windows reports for them. This makes it aim better (see [the test](model-test.md)). The list goes only to the built-in model, never to another server. Aster starts loading the model as soon as you start typing or say the wake phrase, which hides most of the 6 to 7 s load. Screenshots are sent at 1280 px wide, and the model can ask for a sharper one. It answers in one short line and may add keyboard follow-ups, so typing a search and pressing Enter is one step. A step takes about 2 to 5 s while another program is using the GPU heavily, and less when the GPU is free. GPU-heavy apps such as Unreal Editor or games slow Aster down.

The model sleeps after **Unload when idle** minutes (Settings → Model, default 5). Sleeping frees about 17 GB of VRAM, measured at 19.8 GB down to 2.6 GB. Waking costs about 6 s on the next task. **Unload models now** in Settings → System frees everything immediately. Settings → System also shows live GPU, VRAM, RAM, CPU and step timings. Helper processes (the model server, Whisper and the Python voice workers) are tied to Aster and exit with it, even after a crash.

If the header says Windows instead of Qwen, open Settings → Model and press **Set up**, and check for an ASTER_URL override.

## Another vision server

To replace the installed local model, supply a trusted local or hosted **vision-capable chat completions** server. Choose a model with strong screenshot grounding that understands image_url JPEG data URLs and returns plain JSON in choices[0].message.content. Text-only models cannot operate the screen.

1. In Settings enter the full URL, for example http://127.0.0.1:11434/v1/chat/completions for a compatible server already running there, or the HTTPS chat completions URL from your provider. Enter its exact installed or deployed model ID and bearer key if required. Editing the URL clears the key.
2. Under Settings → Model enable screen tasks and save. Custom provider details last for this process. For repeated use the process can read ASTER_URL, ASTER_MODEL and ASTER_KEY at startup. Set the URL when providing a key. Prefer the masked field on shared machines. An environment override requires enabling vision each session. The bundled server is enabled automatically when installed.
3. Open a browser on the primary display. Try “Find the documentation link on the current page, open it and report the page heading.” Check the destination before allowing screen sharing. Approve only prompts you understand. Use F8 if the proposed step looks wrong. Opening a page may transmit information to its site.
4. Aster sends the goal, action history and a new primary-screen JPEG at each observation. It validates one action, checks the window title, handle and sampled pixels again before execution, then observes the result. It can click, double-click, right-click, move, scroll, type, press supported keys, launch the four listed apps, wait, report completion or ask for help. A changed frame triggers reassessment. There is no fixed observation count. Requests time out individually after 65 seconds. Model completion claims can be wrong.

## Updates

The version is shown at the bottom right. Aster asks GitHub once a day whether there is a newer release. The request contains only Aster's version, but GitHub sees your IP address, as with any website. Turn this off under Settings → System → **Check for updates automatically**. Nothing is installed until you click **Update and restart** or say “update yourself”. Aster then downloads the installer from this project's releases, compares its size and SHA-256 checksum with the ones GitHub publishes, closes, updates and opens again. If the update fails, the previous version is put back. Settings, saved commands, reminders and models are kept. The installer itself is not signed.

## Diagnostics

`logs\aster.log` records timings, state changes and errors: model load, per-step model latency and token counts, wake scores, transcription times and helper output. It does not record task text, typed text, transcripts or screenshots. It rotates at 2 MB and keeps three old files. **Open log folder** is in Settings → System.

## Privacy and limits

* Treat the entire primary display, including notifications, as shared for a vision task. Hide private material first. There is no automatic redaction. The selected provider controls retention. Aster keeps its UI log in memory and does not save recordings or screenshots. F8 cannot recall data already sent.
* Screen content may contain malicious instructions. The model is asked to ignore them. Always verify the actual action, text, target and likely effect. Never delegate credentials, security prompts, financial transactions, shell commands or sensitive submissions. Approving a click or Enter can commit an operation. Input checks reduce accidental actions but cannot guarantee the right target, especially when a page moves or a popup appears.
* Use a single primary monitor and ordinary unelevated apps. Protected content, elevated windows, full-screen games, rapidly changing interfaces, unusual scaling and small controls may fail. Keep Aster open to listen for the wake word. Unrestricted scripting is not supported. Dragging works within one window. Speech accuracy depends on the microphone and installed recognizer. If a request was misheard, cancel and type it.
* HTTP errors usually indicate an incorrect endpoint, key or model. Invalid output requires a compatible multimodal model. Refocus the target and release modifiers if input is blocked. Blank audio or missing voices may require an installed speech pack or working default playback device.
