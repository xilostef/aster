# Building Aster

Close the running copy before rebuilding. Run src\build.cmd with x64 MinGW-w64 g++ supporting C++17 on PATH, .NET Framework 4.8 and Windows 10/11 SDK metadata installed. The build statically links the GCC runtime and embeds the window host, HTML, CSS, and JavaScript into the executable. WebView2 SDK 1.0.4402.50, the x64 loader and NAudio are included beside the executable. Retain the included license files.

Desktop.cpp implements the native command parser, allowlists, cancellation, process launch and SendInput controller. It also marks Aster's own input and notices the user's (Hands.cs is the C# side). Eyes.cs watches the screen for the first calm moment and for changes while the model answers. App.cs owns the asynchronous approval and execution loop. Vision.cs handles capture, frame comparison, HTTP transport and action validation. Speech.cs uses System.Speech for recognition and Windows Runtime or SAPI for synthesis. Checks.cs contains the integrated tests.

From PowerShell in the extracted directory run

    Start-Process .\Aster.exe -ArgumentList '--test results.txt' -Wait
    Get-Content .\results.txt

`tools\test.ps1` runs logic, phrases and desktop at the same time and then voice, in about 50 seconds. `phrases` tests every wake phrase with several voices. The suite also covers command classification, the approval rules, plan and memory context, native screen sampling, and the full voice path. `tools\release.ps1` builds the single-file installer into `dist`. The voice part covers Piper speech of “Hey Jarvis, open Calculator…” through the wake engine, end-of-speech detection and Whisper. If VB-Audio Virtual Cable is installed, the same audio is also played through a real Windows recording device. It also checks that the selected microphone delivers live audio. `--test-voice <file>` runs only the voice checks, four times.

`--workflow <tasks.txt> <transcript.txt>` runs each line of a task file through the live model as a normal task and writes a timed transcript. Lines starting with `@launch` open a program or URL first. Approval requests are refused and recorded. `tools\workflows` has examples. They are harmless, and nothing is saved, sent or deleted. `tools\ui_preview.py` renders each UI state to `dist\preview-*.html` for design review in a browser.

Use a normal unlocked desktop. If Windows keeps another window active, click the first field of the Aster input test within 72 seconds. This test generates speech in memory, recognizes “press Tab”, dispatches it into its own two-field window and checks focus, Unicode input, clicking, cancellation, capture, stale-window handling and a simulated vision response. It moves the pointer. The checks briefly open an attached mic and do not save audio. The test bypasses interactive approval only for its controlled test inputs. Test-results.txt contains the build run. The sample and recognition tests do not measure your microphone or accent. See the separate live run notes for the real desktop task.

## Setup and its parts

`src\Catalog.cs` lists every part that setup downloads: address, size and SHA-256 checksum. `Aster.exe --fetch <folder> <all|shared>` downloads them without the window; `shared` leaves out the AI model. `tools\fresh_setup.ps1` checks that the voice parts work on a PC without Python.

Set `ASTER_PORT` to run a development copy, with its own model server, next to an installed Aster. `ASTER_FREE` (MB) makes that copy act as if only this much card memory were free, so that a smaller card can be tried. `ASTER_WIDTH` sets the picture width for `--answers`.

`Aster.exe --look <file> "<goal>=><right control>"` saves the current screen and its list of controls. `Aster.exe --decide <folder> <rounds>` asks the model for its next step on each saved screen, with and without the list, and clicks nothing. Results are in [model-test.md](model-test.md).

`Aster.exe --answers <folder> <name part>` asks for one step on every saved screen in the folder whose name contains that part (`*` for all) and writes the actions, places and times to `answers.json`. It clicks nothing. A screen's `.json` may also contain `history` (what happened before) and `"plain": true` (leave the list of controls out).

`Aster.exe --ask <folder> <rounds>` puts each line of `questions.txt` in that folder to the model, together with a screen saved there by `--look`, in the normal and the Jarvis manner, and writes `ask.log`. It clicks nothing. Facts in an optional `memories.txt` are used as in the app. Use it after changing what the model is told about Aster.

## Parts by others

The app uses .NET Framework 4.8, Windows Runtime voices, a C++17 controller, and its own copy of Python 3.13 for the voice. Setup also places Microsoft’s Visual C++ runtime files next to the programs that need them. They come from the [msvc-runtime](https://pypi.org/project/msvc-runtime/) package and stay under Microsoft’s terms. Third-party components have their own terms. Sources include [Qwen GGUF](https://huggingface.co/unsloth/Qwen4-35B-A3B-GGUF), [llama.cpp](https://github.com/ggml-org/llama.cpp/releases/tag/b13368), [Piper](https://github.com/OHF-Voice/piper1-gpl) and [Northern English male](https://huggingface.co/rhasspy/piper-voices/tree/main/en/en_GB/northern_english_male/medium), trained on [OpenSLR 83](https://www.openslr.org/83/) under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/).
