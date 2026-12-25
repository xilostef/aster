# Changelog

## 2.0 (2026-12-25)

**New**

- **The bar.** While Aster works, the window makes room for a slim bar that shows what Aster hears, does and answers. You can type into it, drag it, pause, stop, and approve there. Answers and reminders always appear on it when the window is closed, minimized or behind another program. It replaces the compact panel.
- **Live voice.** After a command you can go on talking without the wake phrase, and change your mind while Aster works: "no, the blue one", "wait", "go on", "stop". Aster notices when your sentence is finished and starts after about 0.4 instead of 0.8 seconds.
- **Show me.** Aster marks where to click instead of clicking, one step after the other. Ask "where is the eraser?", or switch to it in the middle of a task.
- **Taking over.** Aster pauses as soon as you use the mouse or keyboard, and goes on when you press Resume. Esc twice stops it.
- **A new model**, Qwen4-35B-A3B. It finds controls that a program does not name much more often (79 instead of 50 of 100 in the test) and sees a sharper picture. Coming from 1.4 you download about 30 GB once; the old model keeps working until then.
- **Smaller cards, experimental.** NVIDIA cards with 8, 12 or 16 GB can run screen tasks with part of the model in RAM, more slowly. This was only measured by limiting a 24 GB card.

**Changed**

- Steps are faster: about 2 seconds in the middle on an RTX 4090. Aster thinks as soon as the screen is calm and starts over when the window goes on changing.
- Aster never switches protection off, not even with an approval.
- Aster checks that a drawing really appeared.
- The model gets up to 100 named controls of a window. In Paint, the lower toolbar with the eraser used to be cut off.

**Fixed**

- Aster typed into a search box without clicking into it first, so the text went nowhere.
- After a start with Windows, reminders, memory and the update check did not load until the window was opened.
- Closing the window while Settings was open left the wake word and F9 off.
- While Aster worked, the taskbar could end up behind other windows.

## 1.4 (2026-12-23)

**New**

- Long-term memory. Say "remember that my project folder is D:\Work", and later "open my project folder". Ask "what do you remember?", or say "forget my project folder". Aster remembers only what you ask it to, on your PC, and you can read, edit and delete it in Settings → Memory.

**Fixed**

- Aster knows what it is and that xilostef made it. It used to name Google or Alibaba as its maker, praise their engineers, and disagree when its maker said so.

## 1.3 (2026-12-23)

**New**

- Set up inside Aster. One button downloads the AI model and the voice parts, checks them and starts them. No Python and no script. You can pause, close the window or restart, and continue later.
- Aster checks your graphics card and free disk space first, and says plainly when a card is too small.
- Better aim. The model now also gets the names of the buttons and fields in the window. On 15 saved test goals it chose the right place 30 of 30 times, instead of 20 of 30.
- Aster asks before it changes a switch, choice or slider in Windows Settings, unless you asked for that change.
- A new README and a [guide](docs/guide.md).

**Changed**

- `Restore-Local.ps1` is gone. Setup replaces it. An existing model folder keeps working and nothing is downloaded again.

## 1.2 (2026-12-23)

**New**

- Updates inside the app. Aster asks GitHub once a day for a new release, shows what changed, and updates with one click or "update yourself". The download is checked against its published SHA-256 checksum, and the previous version is put back if an update fails.
- The version is always visible at the bottom right, and Settings → System has a "Check for updates" button.
- Follow-ups: after "draw a house", you can say "now add a sun next to it".
- The panel stays small after a task, so the result remains visible. You can turn this off under Settings → Control.
- Reminders and alarms at a set time: "remind me at 5 pm to stretch", "wake me up at 7 tomorrow". Timers and reminders survive a restart.
- Instant answers without the vision model: sums ("15% of 80") and unit conversion ("5 miles to km").
- Window commands: minimize, maximize, close or snap a window, show the desktop, take a screenshot, lock the computer.
- "Do that again" repeats the last command.
- "Open a new Notepad to write..." opens a new window at once.

**Fixed**

- Fixed garbled typing in Notepad and other apps that read keys slowly. Longer or multi-line text is now pasted in one go and the clipboard is put back afterwards. Short text is typed at a slower pace.
- Aster no longer tries to save a file when the task did not ask for it.

## 1.1 (2026-12-23)

- Drawing in apps such as Paint: lines, boxes, circles and curves.
- Dragging sliders, selections and objects inside a window.
- Typing text with several lines.
- Compact mode shows the executed steps in a small box.
- A video playing behind the active window no longer stops a task.
- Starts a new document instead of typing into an open file the task did not mention.
- New license with required credit to xilostef.

## 1.0 (2026-12-23)

- Jarvis mode, and "Hey Aster" as the normal wake phrase.
- Wake phrase and command in one breath.
- Instant skills: timers, reminders, volume, media keys, status report and date.
- Far fewer needless approvals.
