# Which model sizes are good enough?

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
