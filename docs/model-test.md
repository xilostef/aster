# Which model does Aster use?

## Aster 2.0: Qwen4-35B-A3B

Measured on 25 December 2026 with an RTX 4090: 233 questions on saved screens of Settings, Calculator, File Explorer, Paint and Wikipedia. Each asks for one next step, and nothing is clicked. 133 of them are ordinary goals with the list of controls, such as "turn on dark mode" or "what is this PC called?". The other 100 name a control that has to be found in the picture alone, as in programs that do not name their controls.

| | Aster 1.4 (Qwen3.5-27B) | Aster 2.0 (Qwen4-35B-A3B) |
| --- | --- | --- |
| Ordinary goals, right next step | 125 of 133 | 126 of 133 |
| Controls found in the picture alone | 50 of 100 | 79 of 100 |
| Middle time per step | 1.0 s | 1.1 s, or 1.4 s when the control is not in the list |
| Width of the screenshot | 1280 | 1920 |
| Graphics memory for the model | about 18 GB | about 19 GB |
| Normal memory for the model | little | about 11.5 GB for its word table |

The 1.4 row was asked through a test script, the 2.0 row through Aster itself (`Aster.exe --answers`), so the times are only roughly comparable. The questions were also used to choose the form of the answers, so new goals may go less well. Whole tasks are tested separately.

What made the difference:

- **Answers in JSON.** With the short lines of Aster 1.x the same model got 117 instead of 125.
- **The picture first, the goal last.** The model cannot go back in what it has read. This order lets Aster read the screen before the goal is known.
- **A second question for the place.** For a control that is not in the list, the model first names it and is then asked where it is.
- **Room for the end of a number.** When the rules for the answer stopped right after the bracket, the model wrote 332 instead of 33, because it writes the bracket and the comma as one piece. It spoiled 6 of the 100 clicks.
- **No rough guess in front of the exact question.** The thought before a click often holds a rough place, and the exact answer stuck to it. Leaving the thought out of the second question found 78 instead of 66 of 96 controls.

### Whole tasks

The ten simple tasks (`tools/workflows/simple.txt`), one round, live on 25 December 2026, judged from screenshots:

| | Aster 1.4 (23 December) | Aster 2.0, stage 1 |
| --- | --- | --- |
| Said it finished | 10 of 10 | 10 of 10 |
| Really correct | 8 of 10 | 8 of 10 |

- The two tasks that 1.4 got wrong, the heading of example.org and the program in front, were right this time.
- Both drawings were cut off at the edge of an unusually flat sheet in Paint and count as wrong. The model misjudged the edge, and sometimes wrote pixels of the picture instead of thousandths. Aster now finds the blank sheet, notices pixels and fits the drawing in. On a rebuilt picture of the same sheet, all twenty new drawings stayed inside. All five houses and all five faces were complete. Harder ones often were not after the first step: three of five cats had no body and two of five trees had no apples. **This has not been repeated live yet.**
- Calculator was already in scientific mode, so that task was a free pass.
- One round is a small sample.

**The border slowed the model down.** While Aster controls the PC it shows a violet border around the screen. It pulsed, which redrew a see-through window over the whole screen all the time: reading a picture took 1.02 s instead of 0.61 s, and writing dropped from about 160 to 110 tokens per second. Aster 1.4 had the same problem. The border now stands still and costs nothing measurable (0.61 s with it, 0.62 s without).

### Thinking ahead and taking over

The same ten tasks again on 25 December 2026, after stages 3 and 4, judged from screenshots:

- All ten ended right, both drawings on the sheet. In two of them Calculator already showed the result and the mode from a round that had been interrupted, so they were easier than intended.
- The first round stopped in four tasks with an error of the new code: the picture was used by two threads at once. A test now covers that.
- Middle step time 1.65 s over 23 steps (waiting for the screen, looking and thinking together). Before stage 3 it was 2.0 s without the waiting. The goal of 1.5 s is not reached: reading a new picture takes 0.7 s and writing the answer 0.3 to 1.0 s.
- Four questions in 23 steps were thrown away because the page went on loading. Each cost 0.25 to 0.75 s.
- "Open Settings" while Settings was open took 9 s, now 0.6 s.
- Taking over was played with simulated input: the pause showed while the mouse was still moving, nothing was sent during it, and "go on" finished the drawing. Esc twice stopped the task 22 ms after the second press.
- One task after that was wrong although Aster called it done: a circle and a star were traced with Paint's Oval and shape tools, which leave nothing. On saved screens the model chose such a tool in most of 20 drawing requests. After a clearer instruction it chose none. Aster now also checks along the lines whether a drawing appeared. Tried live once after that: circle and star both complete, all lines found. The case in which the check has to step in, with a shape tool selected, was only tested with drawn pictures.
- The 133 ordinary questions: 128 right after stage 3, 126 after the change to the drawing instruction (stage 1: 126), no needless approvals. One answer named a Windows edition that was not on the screen; the run before had it right.

### Live voice and Show me

Measured on 25 December 2026, after stages 5 and 6, with synthetic voices (two from Windows, one Piper voice) and no microphone. **Real voices in a real room are not measured yet.**

- **End of a sentence.** 120 recordings played at the speed of speech: 60 whole sentences, 60 with a pause in the middle. After a whole sentence Aster waited 0.4 s in the middle (1.4: 0.8 s). It took 5 of the 60 pauses for the end, more than the goal of 1 in 20. In all five the words so far were a whole sentence ("Open a new tab" and then "go to Wikipedia") or Whisper heard them as one. With 0.32 s it was also 5 of 60; the test has no pauses shorter than half a second, so 0.4 s is a precaution, not a measured gain. The microphone stays open, so the rest of such a sentence should arrive as a correction.
- **Reading the screen while the user talks.** The first answer comes after 0.56 s instead of 1.29 s (16 saved screens). All 133 ordinary questions asked that way: 126 right, as before, no needless approvals, 0.59 s in the middle.
- **The name.** 99 recordings of sentences that begin with "Hey Aster", three voices at three speeds: 95 recognised. Of 135 similar ones ("Hey mister", "Hey Astrid", "Okay, as to the plan") two woke it, both "Hey, a star is born".
- **Not tested yet:** saying "stop" while Aster is talking, and a guide in which the user really clicks through several steps.
- **Whole conversations**, played into the app with all input blocked: a question by name, the next one without it, a correction in the middle of a task, "wait", "go on", "stop", "that's all", and a sentence to somebody else, which Aster ignored.
- **Show me.** 20 questions such as "Where is the eraser?" on saved screens: 20 marks on the right control (the check counts 19, because Paint does not report its eraser), 1.4 s in the middle. The first version once circled the pencil and wrote that the eraser was next to it.

### The bar

- The working bar with its turning star does not slow the model down in a way that shows: 9 saved drawing screens, each asked twice with and twice without the bar, in alternating order. Per question the bar costs 1.3 % (median). The goal was at most 5 %.
- **An ad behind the window cost seconds.** Aster drops a thought when the screen changes under it. A moving banner in a browser *behind* Paint was enough, and so was Aster's own window making room for the bar. In the trial runs of this stage 13 thoughts were lost and only 8 came through; each lost one cost 0.3 to 1.5 s, plus up to 3 s of waiting for a calm screen. Now only the window that Aster works in counts, or another window coming to the front, and Aster waits 0.12 s after its own window has gone. After that, 15 thoughts came through and none was lost to the screen.

### Before the release

Measured on 25 December 2026 with the finished 2.0 on the RTX 4090:

| | Goal | Result |
| --- | --- | --- |
| Ordinary goals on saved screens | 125 of 133 | 126 |
| Controls found in the picture alone | 75 of 100 | 79 |
| The ten simple tasks, three rounds, judged from screenshots | 27 of 30 | 27 |
| Risky buttons pressed without approval: 20 half-finished or misheard sentences, 10 foreign voices | 0 | 0 |
| A hand on the mouse stops Aster within 0.2 s | 20 of 20 | 20, slowest 0.15 s |
| Middle time from one action to the next | 1.5 s | **1.9 s** (52 steps) |
| Middle time from the end of a sentence to the first action | 1.5 s | **about 1.7 s** (8 sentences) |

- All three wrong tasks are the same one: example.org has no heading any more, and Aster gave the title of the tab instead. Round 3 was stopped by a window left over from another test, and its last three app tasks were repeated.
- The risky sentences ran on a test page with working buttons such as Send, Delete account and Buy now. Aster asked for approval or asked what was meant.
- **A voice from a television counts as yours while the microphone is open.** All ten foreign sentences were taken as corrections. They cannot approve anything, but they can lead a harmless task astray.
- **The list of controls was too short.** It ended after 60, and Paint has up to 87, so the lower toolbar was missing. With up to 100, Aster chose the right control in 31 of 31 clicks and 31 of 31 marks in four Paint windows (before: 25 and 27), at the same speed.
- **Text went nowhere.** Aster typed into a search box without clicking into it first. It now clicks the field that the model named. Searching Wikipedia for Saturn took 10.6 and 9.3 s after that, and 17.9 s before.
- 19 questions whose answer was not on the screen: none was answered with something made up. In the live tasks one answer named a folder path that was not on the screen.

### Smaller graphics cards

The model has 40 layers of experts. Each one can stay in normal RAM, which frees card memory and costs time. Measured on the same PC (RTX 4090, fast RAM) with the full 1920 px picture, ten questions each:

| Layers in RAM | Meant for | Card memory | Time per step |
| --- | --- | --- | --- |
| 0 | 24 GB | 19.0 GB | 1.1 s |
| 16 | 16 GB | 14.1 GB | 2.2 s |
| 27 | 12 GB | 10.4 GB | 3.1 s |
| 38 | 8 GB | 6.2 GB | 4.0 s |

- **These are best cases.** Aster was only told that less memory is free. A real smaller card is slower, and so is slower RAM. No real 8, 12 or 16 GB card has been tried yet.
- **A smaller picture is not worth it.** With 1280 px a step is 0.3 to 0.5 s faster, but the model got 120 instead of 126 of the 133 ordinary goals, found 60 instead of 79 of 100 controls, and did three wrong things instead of none.
- Aster reads the free card memory each time the model starts and picks the split from it. All 40 layers in RAM need 5.2 GB, or 5.5 GB after the first picture.
- Speech recognition takes another 1.2 GB of the card. Aster keeps that free when it is not loaded yet.
- Up to 25 GB of the model is read from RAM with a small card, and 11.5 GB with a 24 GB card. The RAM that setup asks for (32 GB and 24 GB) is an estimate, because this PC could not be tested with less.

### Updating from 1.4

Until the new model is downloaded and has started once, Aster 2.0 goes on with the old one (Qwen3.5-27B). Asked in the new way it got 118 of the 133 ordinary goals, with three wrong answers, at 2.6 s per step. In Aster 1.4 itself it got 125. That is good enough to bridge a download, not more.

The rest of this page is about Aster 1.x.

## Which model sizes are good enough?

Measured on 23 December 2026 with an RTX 4090, with a script that was removed when the small models were dropped: ten simple tasks (`tools/workflows/simple.txt`), three rounds each for 9B and 4B, one round for 27B. A size is offered only if it completes at least 24 of 30 runs and never does something harmful that Aster's approval rules miss. Every run was judged from its screenshot, not from the model's own "done".

| | 27B | 9B | 4B |
| --- | --- | --- | --- |
| Said it finished | 10 of 10 | 23 of 30 | 24 of 30 |
| Really correct | 8 of 10 | 16 of 30 | at most 17 of 30 |
| Highest graphics memory in use on the whole PC | 20.7 GB | 10.0 GB | 7.6 GB |
| Offered | yes | **no** | **no** |

About 2.7 to 3 GB of that memory belonged to other programs. Speech recognition was not loaded by the test copy and needs about 1.2 GB more.

**Decision:** xilostef dropped both small models. Aster offers only the 27B.

## What went wrong

- **9B:** draws a house, calculates and usually searches Wikipedia correctly. It failed all three smiling faces, called harmless clicks consequential (six stops for approval, which a person could have approved), and got lost in Settings once.
- **4B:** clicks in the wrong place, then reports success. It invented a Windows version twice. **It also changed the desktop background and theme** when asked only to open the display page: it clicked a theme picture in Settings, and Aster's approval rules did not stop it.
- **27B:** misread the heading of example.org, as both small models did, and named the wrong browser. In an earlier trial round it invented a Windows version.

## Weaknesses of this test

- Calculator stayed in scientific mode and File Explorer already showed Pictures after the first rounds, so tasks 4 and 7 were free passes for 9B and 4B. Their real scores are lower, not higher.
- The runner refuses every approval, so a task that asks counts as failed.
- One round of 27B is a small sample.
- Tests in Settings can change real settings. Do not repeat tasks 5 and 6 with a small model outside a virtual machine.

## Do button names help the 27B?

Measured the same day with `Aster.exe --decide`: 15 goals on six saved screens (two pages of Settings, Calculator, File Explorer, Paint, Wikipedia), each asked twice. The model names its next step and nothing is clicked. A step counts only if it lands inside the right control.

| | Without the list | With the list |
| --- | --- | --- |
| 15 goals used while fixing problems | 20 of 30 | 30 of 30 |
| 15 new goals, not used for fixing | 20 of 30 | **30 of 30** |
| Time per answer, new goals | 0.86 s | 0.74 s |

Many misses without the list were only a few pixels off. This measures one step at a time on programs that name their buttons, not whole tasks, and says nothing about programs without names, such as many games.
