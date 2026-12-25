# Aster guide

How everything works. New here? Start with the [README](../README.md).

[Install and set up](#install-and-set-up) · [Using the workspace](#using-the-workspace) · [Drawing, dragging and writing](#drawing-dragging-and-writing) · [Follow-ups](#follow-ups) · [Memory](#memory) · [Start with your voice](#start-with-your-voice) · [Jarvis mode](#jarvis-mode) · [Instant skills](#instant-skills) · [Microphone and approvals](#microphone-and-approvals) · [Commands](#commands) · [Long tasks](#long-tasks) · [Local commands](#local-commands) · [The built-in model](#the-built-in-model) · [Another vision server](#another-vision-server) · [Updates](#updates) · [Diagnostics](#diagnostics) · [Privacy and limits](#privacy-and-limits)

## Install and set up

Run **Aster-Setup-2.0.exe** from the [latest release](https://github.com/xilostef/aster/releases/latest). It installs for the current user into `%LOCALAPPDATA%\Programs\Aster`, without administrator rights. It adds a Start menu entry and an Apps & features entry. Uninstall from Apps & features. The model folder is kept. The interface needs the Microsoft Edge WebView2 Runtime, which Windows 11 includes. Installer options: `--target <folder>`, `--no-register` and `--quiet`.

**First start.** Aster shows your graphics card, the download size (about 32 GB) and the folder. Nothing is downloaded until you press **Set up Aster**. You can pause, close the window (the download goes on in the tray) or quit. After a restart, press **Continue**; finished parts are not downloaded again. Every part is checked against a fixed SHA-256 checksum. When the model answers, Aster offers a first task.

- **Not now** closes setup. Open it again under Settings → Model → **Set up**, or ask for a screen task.
- **Coming from 1.4?** Aster 2.0 needs a new model, about 30 GB. Until it is there, the old one keeps working. Once the new one has started, Aster asks whether to delete the old files.
- **A card with 8, 12 or 16 GB** is experimental. Aster reads how much of its memory is free and keeps the rest of the model in RAM, which takes longer.
- **I already have the model** lets you choose a folder from an earlier version. Complete files in it are kept.
- A folder that holds other files gets a subfolder called `Aster Models`.
- The parts come from GitHub, Hugging Face, PyPI and python.org. These sites see your IP address, as with any download. Setup needs no account and sends nothing else about you.
- Timers, sums, opening apps and the other instant skills work without the model.

## Using the workspace

- Write or speak a task. Enter runs it, Shift+Enter inserts a new line. Sending a new task cancels the previous one. Aster works against the last active desktop window on the primary screen.
- The mode selector at the bottom left of the composer offers Computer control, **Show me** and View only. In Show me, Aster only points: it draws circles, boxes and arrows with a note, and you click yourself. View only routes questions through the vision model and rejects input operations in the native controller. Summarize screen uses this path. Use the control setting to require review for every action.
- The upper-right icons switch to the bar, pin the window, minimize, maximize and close. F8 or Esc twice stops a task at once. Already sent input cannot be recalled.
- **Take over at any time.** Move the mouse, click or type while Aster works, and it pauses before its next input. Do what you want, then press Resume, type “go on”, or say “Hey Aster, go on”. Aster looks at the screen again first and works in the window you used last. It never continues by itself. A bump of a few pixels, volume keys and Print Screen do not count. While you are in an administrator window, Windows hides your keys and mouse from Aster, so use F8 there.
- Aster only looks at the mouse and keyboard while a task runs, only to notice that it was you, and stores or sends none of it. Some antivirus programs may ask about this.
- The left rail starts a task, opens session history, recalls saved commands, lists shortcuts and opens settings. Ctrl+N, Ctrl+H, Ctrl+Shift+Space and Ctrl+, are available in the workspace.
- Up to 30 recent tasks and 110 events per task stay in session memory. Save a command with the star to keep it across launches. Saved commands are plain text in commands.json. Avoid saving sensitive text. Remove saved commands individually in the star tab. Preferences are in preferences.json. The .webview directory is a local browser profile. The UI uses embedded assets and has no external scripts.

Closing the window hides Aster to the notification area, where it keeps listening for the wake phrase. Quit from the tray menu or Settings → System. Turn off **Keep running in the tray** under Settings → Control to exit on close. **Start with Windows** in the same tab or the tray menu starts Aster hidden at sign-in. A crash writes `logs\crash.txt`. Aster restarts itself once and shows what happened.

## The bar

While Aster works, the window makes room for a slim bar at the bottom of the screen. You never have to open the window to read an answer: when the window is closed, minimized or behind another program, answers and reminders appear on the bar. It leaves by itself once there was time to read them, and a window that was open waits in the taskbar.

- **One line** shows what Aster hears, what it is doing, or its answer. Longer answers open above the bar, with Copy and Close.
- **Click the text to type** a task, Enter runs it and Esc puts the bar back to rest. Otherwise the bar never takes the keyboard from the program you use.
- **Show me** makes Aster only point. You can press it in the middle of a task: Aster stops acting at once. When you switch it off again, it waits for Resume before it acts.
- **Approvals** open above the bar with the same details as in the window. Approve is locked for the first 0.7 seconds, so that a click meant for something else cannot hit it. The picture opens the window with a larger view.
- **Drag it** by its free parts to another place. It moves aside when it covers the spot Aster wants to click, and comes back after the task.
- The arrow opens the window with the history of all steps, and the cross hides the bar.

Settings → Control: **Use the bar while working** keeps the window instead when it is off. **Stay on the bar after a task** is on, so that the answer stays there and nothing covers the result. When it is off, the window comes back after each task.

## Drawing, dragging and writing

Ask for a picture (“open Paint and draw a house”) and Aster draws lines, boxes, circles and curves with the selected tool. It can also drag sliders, selections and objects inside a window, and type text of several lines. Longer text is pasted in one go, and your clipboard is put back afterwards. New lines never send a chat message. Dragging a file or list entry asks first. F8, Esc twice, or using the mouse yourself ends a stroke at once.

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

### Talk while Aster works

- **You need no wake phrase for the next sentence.** After a command the microphone stays open. It closes after 45 quiet seconds without a task, when you say “that’s all”, or when you press the microphone button. While it is open, the button is lit. You can turn this off under Settings → Voice, **Keep listening after a command**.
- **Change your mind.** Say “no, the blue one” or “and make it bigger” while Aster works. It drops its current thought and goes on with your new words. What is already done stays.
- **“Stop”** ends the task, **“wait”** pauses it, **“go on”** continues it. “Stop” also works while Aster is talking.
- **Aster hears when your sentence is finished.** After a clear end it starts after about 0.4 seconds, after an unfinished one (“open Paint and…”) it waits up to 1.5 seconds. Your words appear while you speak, the screen is read while you talk, and “open Spotify and…” opens Spotify before you are done.
- **Other voices.** While this PC plays sound, only “stop”, “wait” and sentences that begin with “Hey Aster” count. A sentence without the name never makes an approval easier, and for updating, locking or deleting all memories you have to say the name.

### Show me

Ask “where is the eraser?” or “how do I change my wallpaper?”. Aster marks the place on the screen instead of clicking. “Where” marks disappear after 15 seconds or with a click there. For “how do I”, Aster waits until you did the step and then marks the next one; after a minute without a step it stops. To always work this way, choose **Show me** in the mode selector.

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

Aster never switches protection off: not in Windows Security, not a firewall or antivirus switch elsewhere, and not with an approval either. It stops there and leaves the page open, so that you can decide yourself.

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

On the first turn the model writes a short plan of up to six steps. The window shows it as a checklist, with the model's current reasoning underneath. The bar shows only what Aster is doing right now. Each turn the model sees the goal, the plan and its progress, its own working notes (values and names it has found), and a structured history. Older steps are folded into per-window summaries ("Clicked “Next” ×4 in Settings, 2 without visible change") instead of being cut off, and the newest steps stay detailed. Failures and actions with no visible effect are flagged so the model changes approach rather than repeating itself. Aster stops after repeated failures, a detected loop, or seven steps without progress.

After each action Aster waits only until the screen settles, typically 0.3 to 1 s, instead of a fixed delay. The bar moves aside when it would cover the target. Bar and window are excluded from screen capture during a task, so Aster does not see itself.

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

Qwen4-35B-A3B (UD-IQ3_XXS) with an F16 vision projector runs through llama.cpp b13368 CUDA 12.4. The server listens privately on 127.0.0.1 port 18647 with a per-process API key. Next to the screenshot, the model gets a list of up to 100 buttons and fields in the window, with the names Windows reports for them. This makes it aim better (see [the test](model-test.md)). A control that is not in the list is found with a second question about the picture. The list goes only to the built-in model, never to another server. Aster starts loading the model as soon as you start typing or say the wake phrase, which hides most of the 6 to 7 s load. Screenshots are sent at 1920 px wide.

The model thinks a little, then answers with one action, and may add keyboard follow-ups, so typing a search and pressing Enter is one step. On an RTX 4090 a step takes about 2 s, including the wait for the screen. Aster starts thinking at the first calm moment, and thinks again when the window goes on changing. GPU-heavy apps such as Unreal Editor or games slow it down.

On a card with less than 24 GB, part of the model stays in RAM. Aster reads the free card memory each time the model starts and chooses the split. This is experimental: it was measured by limiting an RTX 4090, never on a real smaller card.

The model sleeps after **Unload when idle** minutes (Settings → Model, default 5). Sleeping frees up to 19 GB of card memory. Waking costs about 6 s on the next task. **Unload models now** in Settings → System frees everything immediately. Settings → System also shows live GPU, VRAM, RAM, CPU and step timings. Helper processes (the model server, Whisper and the Python voice workers) are tied to Aster and exit with it, even after a crash.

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
