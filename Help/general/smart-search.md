# Smart Search

Smart Search is the search box, made to also answer questions and change things in TrayTrigger. It is on by default; to go back to Search everything, untick **Use Smart Search** under Settings > General > Smart Search. Its two small language models come with TrayTrigger (see The matching models). It runs entirely on this PC and nothing you type is sent anywhere. It doesn't write answers: each one is a command's result, a setting as it is now, your own records, or Help's own words. Its models only help it find those.

While it is on, the sidebar's **Search** button shows a small blue lightning bolt in its magnifying glass, the same bolt that sits beside the panel's title, and it and **Ctrl+K** open Smart Search from any page. Smart Search is for the desktop window: Fullscreen mode keeps the Library's own search, and **Y** on a controller opens it with the on-screen keyboard as before. In the tray menu's search, the last row asks it.

The green shield under the panel's title is the promise above: it runs on this PC, and answers come only from Help and your own records. Replies stay above, newest at the bottom; what you type is matched as you type, in rows just above the box, grouped under headings. Chips above the box match the headings: **All**, then one for each heading, such as **Answers**, **System** or **Activity**, with how many rows it has. A click on one lists only the rows under that heading. The chips show when there are two headings or more; when they don't fit on one line, the last chip, such as **+3**, shows the rest. The keys are shown under the box: ↑↓ to choose, Enter to ask, Tab to complete what's typed, Esc to close.

## What you can ask

- **Find anything**, as Search everything did: a game, a tool, a setting, a help topic or a page. If you only type a game's name, the game comes first.
- **Run a command**: play rdr2, play the witcher 3 without changes, favorite hades 2, hide cyberpunk, open folder for doom, verify files for elden ring.
- **Change a game's settings**: profile aggressive for rdr2, hdr on for this game, cores vcache for cyberpunk, dlss off, close launcher on.
- **Change TrayTrigger's settings**: controller on, theme abyssal, turn on betas, verbose logging on. Smart Search uses the label each setting has on its page.
- **Change Windows' settings** on the System page: hags off, mouse acceleration off.
- **Ask a question**: what did I play this week, how long rdr2 this month, most played (a game with no time given is all its time: how long have I played rdr2; so is asking for a total: total hours played; or say when: last weekend, last December, in 2025, the last 30 days), what changed last night, any problems, is my PC back to normal, how many games, biggest games, my GPU, what version.
- **Ask what something is or how it works**: what is HAGS, what does game mode do, how do tools work, how do I change the theme. Smart Search answers from TrayTrigger's Help, quoting the part of the section that covers it: its start, or the sentences further down that your question is about (it doesn't write answers of its own, so it can't make things up). When that section is about a setting, the reply says how it's set on this PC, with **Show Setting**. When there is more to read, **Show More** opens the reply out, here in Smart Search, to the whole topic: the section that answered first, then the rest under their headings. **Read in Help** opens the Help window at that section, and is what Enter takes; other topics that may cover it are on the **Also:** line. Naming a topic, such as **help hdr**, answers here the same way rather than opening the Help window. When Smart Search isn't sure, it says **Help may cover this** and puts the two closest sections on the **Also:** line instead. A question Help doesn't cover gets "I don't know that one yet".
- **Ask about a setting**: is game mode on, what is verbose logging. Smart Search says how it's set and shows the description that's under it in Settings or System, with **Show Setting**, its On/Off switch, and **Show More** when Help has a page for it. A setting works here as it does on its page: it is named and shown as the page has it (**Disable Mouse Acceleration (Enhanced Pointer Precision) is on**, never "mouse acceleration is off"), and a click on its switch changes it straight away, with no question first and no Undo: the card updates in place, and the switch changes it back. A card left in the conversation follows the setting: change it here, with its switch on a newer card or a command such as **hags off**, and the earlier cards show it straight away; change it on its page and they show it the next time you open Smart Search. For a game's setting, such as **dlss witcher**, **Show Setting** opens the game's Settings on the tab that holds it, with the setting outlined. A button on any page is found by its name too, such as **what's new**, **add tool** or **clear history**: one that only opens or shows something is pressed, and one that adds, changes or deletes something is shown on its page, outlined, for you to press. What each release added is searched too: **crop my artwork** finds the note for it in **What's new in each release**, a Help page made from the What's New notes. A setting with a few choices, such as a game's profile or HDR, has **Change**, which shows the other choices as buttons (**Switch to Optimized**); picking one makes it straight away, as the page's list does. A longer list, such as the themes, is listed, for you to type or pick on its page. Asking for the way it already is, such as **enable hdr** while it's on, gets the same card, saying it's already on. Describing a problem, such as **notifications pop up while I play**, gets the setting that helps with the same buttons, and **Show More** with what Help says about it.
- **Help here first, everywhere.** Any reply that leads to Help, a setting's card or advice for a problem such as grey colors, has **Show More**: it opens that Help page's words out right in the reply, and **Read in Help** takes its place for when you want the Help window.
- **Ask what is in your PC**: what motherboard do I have, bios version, my gpu, how much memory. The answer is what System > Hardware Specs shows, and opens it.
- **Ask about your graphics driver**: is my driver up to date, are there new drivers for my video card. Smart Search says which driver you have and how old it is. On an NVIDIA card it offers to ask NVIDIA for a newer Game Ready driver, as **Check for Newer Driver** on Hardware Specs does; for AMD and Intel it opens their driver page.
- **Ask about a game**: who developed doom, when was it released, does it support controllers, its reviews, can my PC run it. These come from the Steam details TrayTrigger already has for the game, or RAWG's for a game with no Steam listing; the reply says which.
- **Get help with a problem**: my game stutters, it won't start, sound comes out of my TV, colors look washed out, the mouse is jumping, notifications pop up while I play. Smart Search says what to check, and Enter goes to that setting.
- **Read a game's notes**: notes for witcher shows your note on it and its pinned and newest journal entries, with Open Game Details (on its Notes tab) and Play; which games have notes lists them, with Show in Library. Notes also show as their own group when you search, as in Search everything.
- **Copy a game's settings**: copy settings to doom, copy settings from forza to doom. Smart Search opens the Copy Settings box for you, with the game picked; nothing changes until you press Copy.
- **Preview a launch**: play witcher? shows a table of what TrayTrigger changes before, while you play, and after the game exits.

Type **what can I ask** for a list by area. Each example is a button that types it into the box, ready for Enter.

## How it understands you

You don't have to use TrayTrigger's exact words. Words can come in any order, and start, launch and run all mean play. Games are found by their initials (rdr2, botw, witcher3), by part of the name, and with a typo. A small typo is fixed for you, toward TrayTrigger's own words (its settings, pages, Help, your games and tools): **hgas** searches for hags, **stuter** for stutter. A line above the results says so, **Showing results for hags**, with a button that searches for what you typed instead. Only a word TrayTrigger doesn't know is fixed, and only when one word is the clear fix: two letters swapped in a four-letter word, or one letter off in a longer one. Words of three letters or fewer are left alone, and so is a word you're still typing. Roman numerals match numbers, so dark souls 3 finds Dark Souls III.

Every Help section, command, setting and page also comes with questions people ask about it, written ahead of time and built into TrayTrigger, so your own words can find something TrayTrigger names differently: **my laptop game runs on the intel graphics** finds the GPU preference, **how much gaming did i do this week** your stats, **open traytrigger when my pc starts** Start with Windows. Nothing is made up while you type; the questions are part of the app. A change found this way is only offered under **Did you mean**, and needs a yes. Windows' other names for a setting work too: **Game DVR** is Game Bar's captures and background recording, **Focus Assist** is Do Not Disturb, **graphics preference** is the GPU preference, and **zoom**, **UI scale** and **font size** are Text size: **zoom 130** sets it to 130%.

When two games fit equally well, Smart Search never guesses: it lists both under **Did you mean**, and starting one asks for your yes first. Two tools that fit a name are listed the same way.

A button is only pressed by **Enter** when you say what it acts on as well as what it does: **copy diagnostic info** runs, while **copy** on its own lists **Copy Diagnostic Info** under **Did you mean** and asks first.

A question is never taken as a change. **is hags on**, **is rdr2 a favorite?**, **should I turn on game mode** and anything ending in a question mark say how it is now, with the change as a button if you want it. Politeness is fine either way: **can you turn hags off** and **turn on game mode please** are the commands they sound like, and **tell me if hags is on** is the question. **don't start with windows** and **stop using the controller** mean off, and **don't hide doom** or **don't turn hags off** leaves it as it is.

When two lines fit about equally well, the order is fixed rather than chance: after a question, an answer comes before opening a page, and both come before a change; then a setting or command before a problem, before Help; then the one you pick more. A problem comes before Help even when it is only offered under **Did you mean**, so words that describe something going wrong, like **clicking play and nothing happens**, get what TrayTrigger can check first. Asking what something is (what, how, why) puts Help's answer before a setting or page that fits as well. When several Help topics fit equally, such as DLSS Override and DLSS Overlays for **what is DLSS**, each gets its own line, the one that talks about it most first.

**This game** (or it, or no game named at all) means the game picked in the Showcase, the one selected in the Library, or the one running. A chip just above the box always says which game that is and why, such as **Modern Warfare 4 · Showcase**. After a reply, **it** means the game the reply was about, and a second chip says so (“it”: Hades II), for five minutes. The **x** on a chip forgets that game until Smart Search next opens, so a command doesn't go to it by mistake.

**and doom?** runs your last command again for another game. **undo** takes back the last change that has an Undo, such as hiding a game; a setting is changed back with its switch. **close** or **exit** on its own closes Smart Search, as Esc does; to close the game that's running, name it ("close witcher"), or Smart Search asks first. Two commands joined by **and** run one after the other, when each is clear on its own; when only one of them is, Smart Search offers that one and asks first.

## Talking with Smart Search

Smart Search answers in the panel, and every reply is laid out the same way:

- A grey line says where the answer comes from: **From Help**, **From your records** (Play Stats, Activity & History, the Library), **Setting**, **Game**, **Page**, or **Smart Search** when it is talking about itself.
- The answer comes next, in words, such as "HDR is on". Only a leading Yes or No is colored.
- A sentence or two follows, then one row of at most three actions. The first, marked ↵, is what **Enter** in the empty box (or typing **yes**) takes: it opens what the grey line names, such as **Show Setting**, **Open Play Stats**, **Open Game Details** or **Read in Help**. On an answer from Help that quotes only part of a section, it is **Show More**, which reads on right in the reply; after that, Enter is **Read in Help**. Then come its other buttons, such as **Change**, **Play** or **Show More**; a setting's switch sits at the top right of its card. Only something that opens Help or a web page, such as **Read in Help**, is a link, as everywhere in TrayTrigger.
- An answer that lists your games, such as "what games are co-op" or "biggest games", shows each game as Search does, with its icon and a grey line under its name (its size, when it was last played, or its category). Click one to open its Game Details, or right-click it for the same menu as in Search. When the list is one the Library's Filters can show, such as co-op games, games with no profile, or games for kids you haven't played, Enter is **Show in Library**: the Library opens on All Games with just those filters ticked, so it shows the same games. The ticks stay until you press Clear in Filters, as when you tick them yourself. Other lists, such as your biggest games, keep **Open Library**.
- An **Also:** line can follow, with other things your words might have meant, each a button saying what it is: a setting, a game, Help.

Enter never makes a change: putting back a game's settings, starting a game or turning a setting on or off only happens from its own button or switch. Right after a change, Enter does nothing, so pressing it twice can't change anything. A short piece of news, such as "Undone", is one grey line.

Drag the panel's left edge to make it wider or narrower, as with Game Details; it keeps that width next time, and Search everything opens at the same width.

**Clear**, beside the close button, empties the conversation and forgets what "it" meant; Smart Search starts again as when first opened.

To reach a reply's actions without the mouse, press **↑** in the empty box (on a controller, Up): it steps up through them and through a setting's switch, **Enter** (A) takes one or flips the switch, and **↓** past the last, or Esc (B), goes back to the box.

When Smart Search isn't sure what you meant, it says so: it asks **Do you mean...?** before opening a page you didn't ask for, and puts the other close matches on its reply's **Also:** line. When nothing matches, it tells you it doesn't know that one yet, rather than doing nothing.

While you type, Smart Search's own lines come first, then everything Search everything would find, in the same groups (Games, Tools, Settings and so on), with **Show all** when more games match; the list scrolls. ↑ and ↓ choose a line. Right-click a game or tool in the list for the same menu Search everything has: Play, Play Without Changes, Game Details, Edit Game..., and for a tool Launch, Edit Tool... and Run as Administrator.

Before you ask anything, your recent picks show above the empty box, as in Search everything, with **Clear Recent**. Once you have asked something they make room for the conversation; **Clear** brings them back. Press **↓** to choose one, then Enter. The small **x** at the right of one removes just that one, as does **Delete** once it is chosen. A game or tool you play, open or change from Smart Search is added to them, as one you choose in Search everything is. They follow **Remember recent searches** in Settings, and are the same list Search everything keeps.

## What happens when you press Enter

Each line says what Enter does:

- **Opens** goes to a page, a game or a help topic. Nothing changes.
- **Enter runs** makes the change straight away, as its page would: a setting of TrayTrigger, a game or Windows, such as **hags off** or **profile aggressive for rdr2**. The reply is the setting's card, changed, with its switch or its other choices to change it back. Other changes, such as hiding a game, have an **Undo** button until the next reply. A button that only opens or checks something, such as **Task Manager**, **Graphics Settings**, **Get Free Key** or **Check for Updates**, is pressed the same way.
- **Asks first** is for what isn't a setting and its page asks about too, such as force closing a game or removing one from the Library. A card shows what will happen. Nothing happens until you press Enter again, type yes, or press its button. Esc, or typing no, cancels.
- **Shows it** goes to the setting and outlines it, for things Smart Search never does for you: anything that deletes, resets or starts something (such as **Clear Log** or **Run Stutter Check**), can't be undone, needs a password or key, or picks a file.
- **Answer** reads TrayTrigger's own records: Play Stats, Activity & History and your library.

## Learning and suggestions

**Learn and suggest** is one switch for two things, all kept on this PC:

- **Your words:** when you pick a line that wasn't first, or take one from **Did you mean**, Smart Search puts it first for those words next time. An answer or a page is learned from one pick. A line that runs straight away, such as starting a game, comes first as **Did you mean** after one pick and only runs on Enter once you've picked it twice, so one misclick isn't learned. Pressing **Undo** on a change you just picked also forgets the words. Words you taught it with a game in them work for your other games too: after "fire up rdr2" means Play, "fire up the witcher" is offered as **Did you mean** Play The Witcher 3. It never learns a line that asks first, so learned words can't force close or remove a game on one Enter. The words it has learned are listed under the setting, and you can forget any of them, or all.
- **What Smart Search didn't understand:** wordings that found nothing are added to ask-not-understood.txt in TrayTrigger's data folder, which keeps the newest 500. Nothing is sent by itself; you can attach it to feedback if you choose.

Smart Search also counts which lines you use, so a line you pick often comes a little higher. A better match always comes first.

## The matching models

Smart Search uses two small language models from MongoDB (2025, Apache 2.0): mdbr-leaf-ir, the matching model, and mdbr-leaf-mt, the command model. They come with TrayTrigger, and Smart Search runs only with them. They run on this PC and only compare meanings. The matching model: when Smart Search's own words find nothing close, it offers the nearest thing Smart Search knows as **Did you mean**, marked **suggested by the matching model**. When Smart Search already understands you, it stays out of the way, so you'll mostly see it for unusual wordings, such as "let me get into rdr2" or "get rid of the hdr thing". It also reads all of Help, in pieces of a few sentences, and compares your question with each, so a question in your own words can find the right section when they differ from Help's, even when the answer is further down. What it finds and what Smart Search's own words find back each other up; when they disagree, a sure match by words comes first. Help and the commands come with TrayTrigger already read by a larger model the small one is paired with (snowflake-arctic-embed-m-v1.5), so your PC only reads what is your own: what you type, your games and Activity & History. The first time, it gets Help ready once (in the background) and keeps the result in TrayTrigger's local data folder until Help changes. It doesn't write answers, and a change it suggests always shows its card first and waits for your yes, even one that would otherwise run on Enter.

### Games and Activity by meaning

You can describe a game instead of naming it: "a scary co-op game", "fantasy rpg with dragons", "a souls-like game", "a western". Smart Search lists the games in your library whose developer, genres, play modes (co-op, multiplayer), Steam's player tags and description fit (RAWG's, for a game with no Steam listing), with a button to open each. It compares meanings, so a close fit isn't always a right one, and it only knows what the listing says about a game: it can't tell how long a game is. Words that say something goes wrong, such as "steam not detecting my games", get help with the problem instead of a list of games.

A few words are checked against your library rather than read by meaning, and keep the list to the games that match: **haven't played** (never played), **installed**, **favorite**, **for kids** (rated E or E10+ by the ESRB, as Steam lists it, or RAWG for a game with no Steam listing), a developer by name, such as **by FromSoftware**, a launcher (**Steam**, **Epic**, **GOG**, **EA**, **Ubisoft**, **Xbox** or **Game Pass**, **Battle.net**, **Rockstar**, **Amazon**, **itch.io**), a store feature (**co-op**, **multiplayer**, **single-player**, **controller**, **achievements**, **cloud saves**) and one of your collections by its name and the word collection, such as **in my Couch collection**. So "Epic games I haven't played", "controller games for kids" and "co-op games in my Couch collection" each list just those games, and Show in Library opens the Library on the same ones. **Not** and **without** turn one round: "games not on Steam or Epic", "games without achievements". "A relaxing game I haven't played" lists only games you've never started; "something by CD Projekt Red" lists that developer's games; and when none match, Smart Search says so. Words that change a game stay commands: **favorite this game** or **HDR on for installed games** don't list games.

Questions about what happened, such as "when did my sound settings change" or "did my backup work", also find the Activity & History entries that fit, newest first. Only questions about the past do; "how do I…" questions go to Help as before.

### The command model

mdbr-leaf-mt is the matching model's sister. The matching model is trained to find the passage that answers a question; this one to tell whether two sentences mean the same. It matches what you type with Smart Search's commands and settings, and with the wordings you taught it, so "launch rdr2" can find the line you picked for "fire up rdr2". The matching model can't do that safely: it scores "turn on the hdr thing" as close to "kill the hdr thing" as "turn off" is. Help, games and Activity stay with the matching model.

### Where the models are, and removing them

The models come with TrayTrigger, about 50 MB together, in the Models folder beside TrayTrigger.exe. Nothing is downloaded when you turn Smart Search on, and they update with TrayTrigger. Each file is checked against a fixed SHA-256 checksum before it is used. They take no memory until Smart Search opens. Unticking **Use Smart Search** leaves them where they are. They can't be deleted on their own, as Smart Search needs them; uninstalling TrayTrigger removes the model files.

If the models are missing or won't load (a damaged install), Smart Search turns off, a note under the setting says why, and Search everything takes its place. Reinstalling TrayTrigger puts them back; then tick **Use Smart Search** again.

### Memory

They load each time Smart Search opens and use about 130 MB of memory while it is open. The first time after TrayTrigger starts takes about two seconds, as they read Smart Search's wordings once; after that, well under a second. If you type before they have loaded, Smart Search shows **Getting ready** and your lines appear as soon as they are. They are unloaded when Smart Search closes, and Smart Search closes when a game starts, so none of it stays in memory while you play.

## It is still learning

Smart Search is new, and it is still learning the ways people word things: it can miss a question or put the wrong line first. That is why a change it isn't sure of is only offered under **Did you mean** and needs a yes, and why Search everything is one untick away.

## Smart Search and Search everything

While Smart Search is on it takes the place of Search everything: the sidebar's Search button and Ctrl+K open Smart Search instead, and the button shows a small lightning bolt. What Search everything finds, games, tools and the cards on the pages, still shows in Smart Search's list, and Smart Search adds answers, your own records, and settings it can change for you. Both read the same pages, so they find the same settings, including System's tweaks before you have opened System, and both take you to the setting itself.

## Turning it off

Untick **Use Smart Search**. Search everything, Ctrl+K and the tray's search work as before. What Smart Search learned stays in your settings until you forget it.
