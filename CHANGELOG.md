# Changelog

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

- In the finished programs on Windows 11 for x64. 298 of 299 checks passed on this build and none failed. Two results come from the build before, because nothing they look at has changed since: the question of Windows for the rights of an administrator, which needs a person to answer it, and the screens at 300 percent.
- The Gallery opened in 0.61 seconds and used 54 MB of memory.
- Built twice, with the same files both times.

**What to know**

- The programs are not signed, so Windows can warn at the first start. Compare the download with `SHA256SUMS.txt`.
- The README inside the package `JSY.Desktop.Wpf` already names the files of 1.0.0. Follow the one in this repository.
- Not tried yet: Windows 10, a window that moves between two real monitors, a person who works with a screen reader.
