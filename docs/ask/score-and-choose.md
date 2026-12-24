# Ask: score and choose

How Ask decides which line comes first, and what Enter does with it. The rules are measured against the
ranking set in `TrayTrigger.Tests/AskRankingTests.cs`; change a rule only with that set run before and after.

## 1. Plain wording (`AskText.Plain`)

Before anything is matched:

- Politeness comes off: "can you", "could you", "would you", "will you" and "please" at the start, and "please" at
  the end. "can you turn hags off" is "turn hags off".
- "tell me if X" becomes the question "X?".
- "don't X", "do not X", "never X" and "stop using X" become "X off", and turn a stated on or off round: "don't turn
  hags off" is "hags on". A curly quote is read as a straight one.

A game's own words come out first: "star" in STAR WARS isn't favorite, "max" in Mad Max isn't a profile, and a name that
starts like politeness or a "don't" stays whole. A "not" that nothing read makes the line a question (see 2).

## 2. Asking or telling (`AskText.Asks`)

Text asks when it ends with "?" or starts with a question word (is, are, was, does, did, should, what, how, why,
which, when, where, has, have, will, would, could; "do" and "can" only with I, you or a name). "can you", "could you",
"will you" and "would you" before a command are politeness, so they tell.

When it asks, an on or off word describes the state instead of setting it. "is controller on" answers how the
controller setting is, with the change as a button in the reply. Nothing is changed by a question: a line that would run at once is
offered instead (see 5), whatever it scored.

## 3. Score

Every candidate line gets one score from 0 to 1:

- Commands, settings and places: `0.78 × share + 0.22 × cover + bias`. Share is how much of what was typed the line
  explains; cover is how much of the line's own words were typed.
- Help answers: from the word index (title 1, heading 0.75, text 0.5 or 0.3, rarer words weigh more). A sub-heading
  is also found by its parent heading's words. Topics that score the same are ordered by how often they use the
  words, then by how much of the title was typed, then page order. Every topic within 0.03 of the best (up to two
  more) gets its own line, so "what is dlss" lists DLSS Override and DLSS Overlays.
- Matching model suggestions (only when nothing scores 0.7): 0.6 + 0.1 × similarity, under "Did you mean".
- Learned wording: 1.0 (see 6).
- A line you've used before: +0.01 per use, at most +0.04.

## 4. Order (`AskEngine.Rank`)

Best score first, stable. Lines within 0.03 of each other are a tie, put in a fixed order:

1. When the text asks: an answer, then opening a page, then a change. When it tells, no preference here.
2. A command, setting or answer, then a problem, then Help, then "Did you mean". For a question Help answers (what,
   how, why…), a setting's state or a page goes after Help instead; records and commands stay first.
3. The line picked more often.

Then: lines under 0.5 are dropped, at most 7 are shown. If Ask's best line is sure (0.8 or more) its lines come
before the game and page search results; otherwise after, and always after when only a game's name was typed.

## 5. Enter

Enter takes the first line. A guess is offered rather than done: anything under "Did you mean", or a page that wasn't
asked for, gets "Do you mean…?" first. `AskEngine.HoldBack` puts a change there when:

- the text asks;
- the line scores under 0.8;
- it leaves out a second thing to do: words joined by "and", "then" or a comma, or another command word.

A sure change runs on Enter, to a game or Windows too, as its page's switch does. What a page asks about (force close,
remove) shows its card first. Two games or tools that fit equally are both listed under "Did you mean".

"a and b" runs both when each half is sure on its own and the best single line left words unread. "it" in the second
half is the first half's game.

"and doom?" repeats the last change only when nothing else is said: and, also, same, too, and a game.

A held Enter counts once, so it can't say yes to the card it has just shown, and pressing another reply's button lets a
waiting card go.

## 6. Learning (Learn and suggest on)

When a line is picked below the first, or taken from "Did you mean", its wording is learned:

- An answer or a page: first for those words from the next time.
- A line that runs straight away (play, launch, a TrayTrigger setting): first, but offered as "Did you mean" after
  one pick; it runs on Enter from the second pick of the same line. Picking another line starts over.
- Undo on the change just picked forgets the wording.
- A line that shows a confirm card is never learned.

## Questions written ahead of time (`AskQuestions.txt`)

Every Help section has questions people would ask about it (1,044 for 441 sections), written from the section's own
text: what is, how do I, symptoms, commands, short and loose wording. Nothing is generated while Ask runs.

Ask's own wordings have them too, in blocks keyed `[> wording]`: 85 for commands, records, problems and pages in
AskQuestions.txt (237 questions, `{game}` for any game), and 101 for settings and pages in AskQuestions.Settings.txt
(160 questions). When nothing else is sure (below 0.8), what is typed that fits one of a wording's questions (0.8 or
more) is asked as that wording, at 0.6 + 0.3 × fit; an answer or a page comes as it is, a change only under "Did you
mean". The model compares with every question as well as the wording. `AskPhraseQuestionsTests`: each question fits its
own wording first, and each wording outside the settings file gives a line on the test host; the settings file's
wordings are checked in the app (`--screenshot-ask`), since the test host hasn't the real settings.

Five things no wording reached when the settings file was written were fixed with it: "about" is a stop word, so
the About page answers to "aboutpage" ("about page", "about traytrigger", "open about"); "performance profiles" is
one word, since "performance" alone reads as "profile"; a setting named only by common words ("Enable Tools") counts
when all of them are typed with an on or off; and a typed "on" or "off" is never the start of a longer word ("off"
in "official"). A setting's wording drops a leading Enable ("hdr off", not "Enable HDR off").

- Words: a section's score is the better of its own and how well the words fit one of its questions (how much of what
  was typed the question has, then how much of the question was typed, both by weight). Only a fit of 0.8 or more
  counts, and it names the section the answer comes from; a looser fit let topics with questions beat ones without.
- Model: each question is one more passage in the Help vectors, so the model compares question with question.
- `AskQuestionsTests`: every question names a real section and finds its own section first. One that lands
  elsewhere is ambiguous (often it is the same words as another once filler is taken off): reword, move or drop it.

Measured 2026-12-13: the ranking set stayed 107/107. The model's nearest section, on 30 fresh phrasings across all of
Help that are not in the file: 14/30 right without the questions, 24/30 with (one got worse). Word matching alone: little
change. Still to do: combine word and model rankings (reciprocal rank fusion), so a model match isn't lost behind a
weaker command line; then the held-out questions written by the user decide.

## Measurements (97 cases, 2026-12-13)

| Step | Right | Enter would make a wrong change |
|---|---|---|
| Before (baseline) | 78 | 9 |
| + asking/telling, plain wording | 89 | 0 |
| + "start with windows" phrase, "turn" as filler | 95 | 0 |
| + tie order, asking only | 96 | 0 |
| + "remove" hints "delete" in Help; Help says how to remove the model | 97 | 0 |

Second round, 107 cases (adds words several Help topics share, and the Enable HDR setting):

| Step | Right | Enter would make a wrong change |
|---|---|---|
| Before | 103 | 0 |
| + Help ties by how often a topic uses the words | 106 | 0 |
| + that before title coverage (Auto HDR had won "what is hdr") | 107 | 0 |
| + tied Help topics each get a line | 107 | 0 |
| + Enable HDR setting in the set, then Help before a setting or page for what/how/why | 107 | 0 |
| + DLSS Override's Help opens with what DLSS is | 107 | 0 |

Tried and left out, because the set showed no gain:

- Tie order "no change first" on every tie: 94. It put the Fullscreen page above **couch time** and Desktop mode
  above **back to desktop**.
- A −0.10 score for changes when asking: no case changed.
- "Did you mean" whenever the top two are within 0.10: 12 cases, all already right; it would only add a step.
- A 0.05 tie window for Help questions: the same results as 0.03, in the set and in the app.
- Help before every other line for Help questions: it put Help above records ("what is running", "what's my gpu").

Was a miss: "how do i remove the model" found Optimizations for Windowed Games (DirectFlip Model), because a word
in a title outweighs one in a heading. Fixed by the everyday hint (remove → delete) and a Help sentence that says
"remove"; the margin is small (0.74 against 0.72), so a Help change near either page can tip it back.

## Held-out questions (67, written by the user, 2026-12-13)

Never used to write questions or tune. Top line judged right, partly right (useful, or the right line second), wrong
or nothing:

| | Words only | With the model |
|---|---|---|
| First run | 21 / 12 / 15 / 19 | 29 / 17 / 19 / 2 |
| After the fixes below | 36 / 11 / 7 / 13 | 49 / 13 / 5 / 0 |

Fixes from it:
- The window's search finds cards by any piece of text ("tt" is in "settings"), so its card lines come after Ask's own
  lines; only a game or tool it names may come first when Ask isn't sure.
- A series by its initials, the rest of the name left off ("cod"), one letter per word, at 0.86.
- "how many tools": the tools, not the games. "what version am I on" with a leftover "on". "TT" is TrayTrigger, and
  "TrayTrigger" in a setting's or card's name says nothing about which.
- A game's play time with no period is all time.
- A record or command at 0.7 or more stays above a Help answer to a question (was 0.8); not asked, a setting's state or
  change at 0.6 or more stays above Help.
- Help sections for what people asked and Help didn't say: accounts and passwords, is TrayTrigger safe (the install
  warning), why some tweaks ask for administrator permission, why some tweaks name NVIDIA, why Ask is experimental,
  Ask and Search.

Still wrong: "what are the profiles used for" (a profile tweak's section, not the overview), "list all my games",
"can I control Windows features from this chat", "see what TrayTrigger changes when I launch a game", and the install
warning without the model.

## Rank fusion: tried and dropped (2026-12-13)

Reciprocal rank fusion (1/(60 + place) from the words' order plus the same from the model's nearest wordings and Help
sections, only when no line was sure, scores kept and only the order changed) was measured with the model on: the 67
held-out questions and 23 probes. One top line got better ("make my old games look better in hdr"), four got worse
("Close TT" went to the scripts Help page, "best performance settings to enable" lost Apply Performance Preset, "close
chrome before playing" lost the command, "does resizable bar give more fps" lost its Help). Ask already folds the
model into its scores (Help: words and model agree for a bonus; wordings: 0.6 + 0.1 × similarity), so fusion counted
the model twice. Not built. Revisit only with a measured reason.

## What things are (2026-12-13)

Help said what TrayTrigger's switch changes but seldom what the thing is, so "what is vrr" found the right page and
quoted the wrong part. 31 tweak and profile pages now open with what the thing is, and Help > General > Glossary has a
short entry for terms with no page (FPS, frame time, stutter, refresh rate, tearing and V-Sync, G-SYNC and FreeSync,
upscaling, DirectX, VRAM, anti-cheat, launcher, UAC, SmartScreen) and lists the rest with the page to read. "What is"
questions are keyed to a page's opening or a Glossary entry; asked what a thing is, a problem line no longer keeps Help
below it; "g-sync" and "v-sync" stay one word in Help. Of 30 "what is" terms, all but "anti-cheat" (the games that use
it) and "vram" (your card's) open on a meaning, with or without the model.

## Everyday questions (2026-12-23)

`docs/ask/everyday-questions.txt`: 206 short commands and questions, each with what should come first, in words. The first
121 were scored by reading: 102 right, 5 related, 14 wrong. What was behind the 14:

- A game the Library doesn't have fell through to a guess, or to another game. Now said ("“doom” isn't in your Library"),
  only where a game's name goes in the sentence (`NameGoesThere`) and only for words TrayTrigger has no use for. A typo is
  never in the first letter ("portal" was Mortal Shell).
- "power throttling off" turned the exemption from it off, the opposite. `NamedInReverse` covers "Exempt the Game From" too.
- "sort games" ran the Tools page's "With Games First": a choice needs a word of its own, not one many labels share.
- "discord", "favorites", "play it", "restore a backup" and "export settings" each led with a line that only shared a word.
