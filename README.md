# Aster

**Tell your PC what to do, and watch it do it.**

Say "Hey Aster, open Paint and draw a house." It opens Paint and draws it. The AI runs on your own graphics card: no subscription, no account, and your screen stays on your PC. Press F8 to stop it at any time. Try it on one boring task today.

![Aster draws a house with a roof, two windows and a door in Paint](docs/media/house.gif)

*Real speed. Aster chose and drew every line itself.*

### [⬇ Download Aster for Windows](https://github.com/xilostef/aster/releases/latest)

Free. Install it, press **Set up Aster**, and it gets everything it needs.

## Three things to try

1. **"Open Paint and draw a house."** Then: "now add a sun next to it."
2. **"Open Calculator and multiply 17 by 26."**
3. **"How much space is left on C?"**

Type it, press F9 and speak, or say "Hey Aster" first. Prefer a butler? Turn on **Jarvis** and say "Wake up, daddy's home."

## Why you might like it

- **It uses the apps you already have.** It looks at the screen, then clicks, types, drags and draws. No plugins.
- **It is private by design.** The AI, speech recognition and voice run on your PC. It does not keep the screenshots and speech it works from.
- **It asks first.** Sending, deleting, paying and similar steps wait for your OK, and so do changes in Windows Settings that you did not ask for.
- **It remembers what you tell it.** "Remember that my project folder is D:\Work." Nothing else is kept, and you can delete it any time.
- **It is quick with small things.** Timers, reminders, sums, volume, media keys and opening apps work at once, even without the AI model.
- **You can read all of it.** The full source is here.

## What you need

| | |
| --- | --- |
| Windows | 11, 64-bit. Windows 10 is not tested |
| Graphics card | **NVIDIA with 24 GB of memory**, such as an RTX 3090 or 4090. Tested on a 4090 |
| Free disk space | about 25 GB |
| Download | about 20 GB, once |

A smaller card cannot run screen tasks. Smaller models were tested, and [they were not good enough](https://github.com/xilostef/aster/blob/main/docs/model-test.md): one changed the desktop background without being asked. Aster tells you before it downloads anything. The instant skills work on any card.

## Good to know before you start

- **It makes mistakes.** It can click the wrong thing or say it is done when it is not. Stay nearby, and do not use it for passwords, payments or anything you cannot undo.
- **It works on your real screen** with your mouse and keyboard, on the main monitor. It cannot control apps that run as administrator, and games usually do not work.
- **Windows may warn you about the installer**, because it is not signed. The source and the SHA-256 checksum of every release are public.
- **What goes online:** setup downloads from GitHub, Hugging Face, PyPI and python.org, and Aster asks GitHub once a day for updates (you can turn that off). Those sites see your IP address. If you connect another vision server yourself, that server gets your screenshots.
- **English only** for voice and instant skills.

## More

[Guide](https://github.com/xilostef/aster/blob/main/docs/guide.md) · [What's new](https://github.com/xilostef/aster/blob/main/CHANGELOG.md) · [Build it yourself](https://github.com/xilostef/aster/blob/main/docs/building.md) · [Report a problem](https://github.com/xilostef/aster/issues)

## Credit and license

**Aster by [xilostef](https://github.com/xilostef/aster).** You may use, change and share it, but every version you share must show this credit clearly: “Based on Aster by xilostef - https://github.com/xilostef/aster”. The exact rules are in [LICENSE](https://github.com/xilostef/aster/blob/main/LICENSE).
