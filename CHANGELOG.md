# Changelog

## 1.0.0-rc.5

2 January 2027. The fifth release candidate. It takes the place of 1.0.0-rc.4, which was never published, and holds its correction too. Everything in 1.0.0-rc.3 is still there under the same name.

**What is new**

- `Lang.Clock` holds the time still for sample data and pictures: `Lang.When`, `Lang.FromNow`, the date fields and the lines of a log then take it for now. `Lang.Now` reads it.
- With large text a question and the window for an error draw their own title bar, so its name and its button to close grow too. In the usual text size Windows still draws it.
- The check of all widths in `JSY.Desktop.Testing` also finds a name that breaks inside a word although its row has room. It needs neither keyboard nor pointer any more, so several can run side by side.

**What is corrected**

- What was just shown, such as the result of a job, stays in view when something above it grows, for example because a second warning comes. Before, its lower edge could be cut. It ends when the person scrolls.
- A name in a narrow list keeps its words whole. The other columns that share the room give up to half of theirs.
- The name of a column that moved under the name of the row stands on the first line of its value.
- When the reason below a field comes while the person is in the field, the page moves once, so far that it can be read.
- An ordinary point of a `Timeline` shows only its ring, without an information sign. A symbol with an empty name draws nothing.
- A `ResultHeader` that runs for the first time no longer says "Checking again. This was the last answer."
- In Romanian a folder is always "dosar".
- A window with common parts prepares less at its start.
- A test no longer presses or photographs while another window still lies over its own.
- A test of a window that hangs in Wine says why: an announcement for a screen reader never comes back there.

**What the guide says better**

- Read `Jobs.Active` once and keep it. The example of `AddStep` shows a row with a button that is not urgent. The template says what live checks need on the computers of GitHub.

**How it was tested**

- On Windows 11 for ARM64, on computers of GitHub: all 321 live checks passed, and so did every other part of the complete test that runs there. Each screen of the Gallery in light, dark and contrast, narrow, with large text and at other scales, in English and Romanian, the way through it with the keyboard, the example, and an application made from the template.
- On a Windows Server for x64, also of GitHub: all 321 live checks, the template and the folder of the Gallery passed. This is no Windows 11.
- On Windows 11 for x64, in a virtual PC, with the same library: all 321 live checks, every screen of the Gallery at every width and the application from the template passed. So did a helper with the rights of an administrator, and a No to the question of Windows. The screens were not all photographed there again.
- The start, in turns with the candidates before, on three computers with Windows 11 for ARM64 and 240 rounds: a window with common parts opens as fast as with 1.0.0-rc.2. The difference was 0.5 thousandths of a second. In the virtual PC with Windows 11 for x64, in 18 rounds, it opened in about half a second with both, and the middle of the differences was 11 thousandths in favour of this one. Single rounds differ by more than that.

**What to know**

- A very long word can still break in a narrow list, because the other columns give at most half of their room.
- The pictures of the questions are taken in the wide size only.
- The check of all widths can say that a layout never comes to rest when a value below the row is empty. No window hangs. Give such a value a word until 1.1.0.
- Put off until 1.1.0: window tests in Wine without a stand-in of each application, and a list in a panel that gets too low.
- The programs are not signed, so Windows can warn at the first start. Compare the download with `SHA256SUMS.txt`.
- Not tried yet with any version: a person who answers the question of Windows for the rights of an administrator, Windows 10, a window that moves between two real monitors, a person who works with a screen reader.

## 1.0.0-rc.3

30 December 2026. The third release candidate. It corrects what two applications met on the second one. Everything in 1.0.0-rc.2 is still there under the same name.

**What is new**

- After the folder of an application was moved, the entries that Windows keeps of it follow at the next start: the start with Windows, "Open with" and the messages. An entry that leads to another copy, or to a drive that is only missing at the moment, stays as it is, and so does one that the person took out.
- `Lang.Replaced` names the words of the library that gave way to words of the application with the same name. The template has a test for it.
- A mistake in the code of a job, a command, a setting, a field or a question stands in the log with its place, and a check of `JSY.Desktop.Testing` fails with it. The person still reads only that something did not work.

**What is corrected**

- Several lines of a settings page could end with the same button, such as "Open", and a screen reader said only that word. The name now goes on with the title of the line: "Open, Licence". A name that the application gave a button stays.
- A line no longer ends inside a short word with a hyphen, such as "într-un", "oprește-l" or "e-mail".
- `Screen.Item` in a test refuses a line of a menu that is off, with the reason that stands there. Before, it pressed what a person cannot press.
- `Pressable.From` in the list of a picture names the words from which a text was really made, and no longer another text that also fits.
- Tests can refer to an application when only one of the two brings .NET with it. The SDK stopped them with NETSDK1150 or NETSDK1151.
- The template named its list `items`, as the library names the number of items, so work counted in items showed no number. The key is `items.title` now.
- On the ARM64 computers of GitHub, a terminal that asks for an update of WSL came in front of a window under test. The template keeps it away.
- `.github/desktop.ps1` of the template in 1.0.0-rc.2 ends every terminal on a computer of GitHub. On the Windows Server there one of them carries the run itself, so the run stops. It now leaves a terminal alone that was open before.

**How it was tested**

- On Windows 11 for x64: all 313 live checks passed, and every other part of the complete test except the limits for time, see below. Each screen of the Gallery was photographed in light, dark and contrast, narrow, with large text and at other scales, in English and Romanian. The way with the keyboard, the example, an application made from the template and work with the rights of an administrator passed too. One live check, the look of a second button under the pointer, failed once and passed 53 times after it. The cause is not known.
- On Windows 11 for ARM64, on computers of GitHub: all 313 live checks passed. So did every other part of the complete test that runs there: each screen of the Gallery in light, dark and contrast, narrow, with large text and at 150, 175 and 200 percent, in English and Romanian, the way through it with the keyboard, the example, and an application made from the template.
- The 589 pictures of the screens were compared with those of 1.0.0-rc.2. More than 460 are the same in every byte. The others differ in the time, the computer, a movement or the place of the keyboard.
- On a Windows Server for x64, also of GitHub: all 313 live checks, the way with the keyboard and the template passed. This is no Windows 11.
- The one folder with an ordinary account on all three, and on Windows 11 for x64 also with the account of an administrator: the first start, the way to another drive, an update beside the same `Data`, and a folder without write access. The settings stayed, nothing was written outside `Data`, and the entries of Windows followed to the new drive.
- Copies of two applications ran the checks of their windows with trial packages of this source, in Wine. One passed completely. In the other, two long walks through all screens ran out of time, as had happened with 1.0.0-rc.2, and the rest passed.
- On ARM64 the Gallery opened in about 0.6 seconds and used about 55 MB of memory. Windows reads new files first, so the start right after a download, a move or an update took about one to four seconds there.
- In a virtual PC with Windows 11 for x64, always in turns with 1.0.0-rc.2 and with the middle of all starts: the first start from a new folder took 8.0 seconds, and 8.2 with 1.0.0-rc.2. Later starts took 1.2 seconds with both, where our own limit is one second.
- Build 18 was made on two computers, with the same files both times.

**What to know**

- A window with common parts opens about 0.1 seconds later than with 1.0.0-rc.2. In 36 rounds the middle was 1.55 seconds, 1.31 with 1.0.0-rc.2 and 1.14 for an empty window. The difference within a round was 0.11 seconds, with a range from 0.01 to 0.25. About 0.02 of it come from two preparations at the start, which the next version leaves out. The rest is not explained yet.
- The name of a button in a settings line is longer now. `Find`, `Ask` and `Invoke` of `TestWindow` still find it as "Open". Where several buttons of a page begin like that, `Invoke` names them and asks for the whole name, "Open, Licence". Before, it pressed the first. The names in the lists beside pictures change too.
- Known, and left for a later version: beside an open panel a long name in a list can break inside a word. In a narrow list the name of a column can stand in the middle beside a value of two lines. While a person types, the reason below a field can be out of sight until the next press.
- An application made with an earlier template: rename `items` in `Words/App.json` and in the two places of `MainWindow.cs`, when it counts work in items.
- The programs are not signed, so Windows can warn at the first start. Compare the download with `SHA256SUMS.txt`.
- Not tried yet with any version: an answer of a person to the question of Windows for the rights of an administrator, Windows 10, a window that moves between two real monitors, a person who works with a screen reader.

## 1.0.0-rc.2

30 December 2026. The second release candidate. Two applications were built on the first one, and this one has what they met. Everything in 1.0.0-rc.1 is still there under the same name.

**What is new**

- One folder that a person can carry along. `<JsyPortable>true</JsyPortable>` publishes an application with only its program at the top, every other file in `App` and an empty `Data` for all that it keeps. An update replaces the program and `App`, and `Data` stays. The Gallery and every application made with the template come like this.
- `AppData.AppFolder` is the folder of the files that an application brings along, such as documents and helpers.
- `PathField.MayBeNew` accepts a folder that the application is going to make. The field says that the folder is new and checks the right and the room in the folder above it.
- `ContentPicker.Below` holds what belongs to a choice of files, such as where they go. With very large text all of it scrolls together, so nothing lies out of reach.
- The button of a menu shows a turning ring while a command chosen in it works, also in the row of a list.
- `InventedDrives` in the test library gives a `PathField` the drives and folders of an invented computer, so a test says the same on every computer.

**What is corrected**

- A start could end with an error now and then, because .NET loaded a part of the program while Windows Presentation Foundation made its lists of them.
- In a low window the reason why a form was refused or a task failed could stand below the edge, and so could what a line unfolds. It comes into view now.
- An error of a command has the words that the application gave it, as the error of a task already had.
- A name with a sign that Windows does not allow, such as `a|b`, is refused with a sentence of the library in the language of the application.
- When its work ends, a row shows what is true then and no longer its last progress.
- A panel that opens with a choice already made gives the keyboard to that choice and not to the first one.
- In a narrow list a mark stands below a name that would break beside it.
- The main button of a row steps back while a panel is open, as every other main button does.
- The open folder in a path is no longer shortened while there is room for its name.
- The limits of a number with a unit are written in groups, for example "From 101 to 65,536 GB."
- The outline of a chosen tick box, radio button or switch stays away from the last letter of its words.
- A test program no longer ends when a window closes while something in it speaks, and it no longer fails when a window speaks at the moment in which the test collects what was said. It counts a split button once when it looks for two main buttons.

**How it was tested**

- On Windows 11 for x64: all 305 live checks passed. So did every other part of the complete test: each screen of the Gallery in light, dark and contrast, narrow, with large text and at 300 percent, in English and Romanian, the way through it with the keyboard, an application made from the template, and work with the rights of an administrator.
- The pictures and sizes were tested on build 15. This release is build 16. Its library and its Gallery are the same files, byte for byte. The test library differs, so every live check ran again on build 16.
- The one folder, with an ordinary account and with one of an administrator: the first start, the way to another drive, an update beside the same `Data`, and a folder without write access. The settings stayed, and nothing was written outside `Data`.
- Two applications were built with these packages and passed the checks of their windows.
- On Windows 11 for ARM64, on a computer of GitHub: all 301 checks that run there passed. In four runs the Gallery opened in 0.37 to 0.64 seconds, as a later start, and used at most 54 MB of memory. The first three runs each failed in one check. Twice the check itself was wrong, and once a window of another program had taken the keyboard. The library was never the cause, and the checks were corrected.
- The Gallery opened in 0.33 seconds on x64 and used 62 MB of memory. This is a later start. When its files are new, after unpacking, a move to another drive or an update, Windows first reads them and scans them for viruses. The window then came after 1.9 to 2.8 seconds on a quiet computer, and after up to 8.7 seconds while two test computers ran side by side on it.
- Build 16 was made twice, with the same files both times.

**What to know**

- Coming from 1.0.0-rc.1: unpack the new Gallery beside the old one and take the folder `Data` over. The folders `runtime` and `Licences` beside the old program are not used any more.
- An application that goes over to `JsyPortable` finds its own files with `AppData.AppFolder`. `AppContext.BaseDirectory` stays the folder of the program. An application that keeps `JsyDotNetFolder` changes nothing.
- The programs are not signed, so Windows can warn at the first start. Compare the download with `SHA256SUMS.txt`.
- Not tried yet: Windows 10, a window that moves between two real monitors, a person who works with a screen reader.

## 1.0.0-rc.1

27 December 2026. The first release candidate.

**What it is**

- Controls for Windows applications with .NET 10 and Windows Presentation Foundation: lists with a side panel, details, forms, guides, choices, logs, long tasks with steps and a stop, notices, help and settings.
- One look for light, dark and high contrast, seven colours, two densities and larger text.
- English and Romanian. Every part works with the keyboard and tells a screen reader its name and state.
- A helper for work that needs the rights of an administrator, so the application itself runs without them.
- A template that makes a complete small application, and a test library that operates it with real keys and photographs every screen.
- The Gallery, a program that shows every part with sample data.

**How it was tested**

- On Windows 11 for x64: 298 of 299 checks passed and none failed. They ran on build 4, whose library and Gallery are the same files as in this release, byte for byte. Two of these results come from build 3, because nothing they look at has changed since: the question of Windows for the rights of an administrator, which needs a person to answer it, and the screens at 300 percent.
- The template and one message of the test library are newer. They were tested in build 5 with all 293 live checks and with an application made from the template. 292 checks passed at once. The one that presses a message of Windows had pressed while the message was still sliding in. It was corrected and then passed four times.
- This release is build 6. It differs from build 5 only in its number and in the README of the library package.
- On Windows 11 for ARM64, on a computer of GitHub: all 289 checks that run there passed. The Gallery opened in 0.36 seconds and used 59 MB of memory.
- The Gallery opened in 0.61 seconds on x64 and used 54 MB of memory.
- Build 4 was made twice, with the same files both times.

**What to know**

- The programs are not signed, so Windows can warn at the first start. Compare the download with `SHA256SUMS.txt`.
- Not tried yet: Windows 10, a window that moves between two real monitors, a person who works with a screen reader.
