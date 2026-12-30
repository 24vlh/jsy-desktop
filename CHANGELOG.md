# Changelog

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
