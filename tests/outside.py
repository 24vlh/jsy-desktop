#!/usr/bin/env python3
"""Where the library reaches outside its window, and where it begins work that nobody waits for. Runs on any system and needs only Python.

An application decides what happens. The library starts no program, writes no file and changes nothing in Windows, except in the parts below, which are made for it.
A new place stops this check. Before you add it here, make sure that only the application or the person can set it off.

Work that nobody waits for keeps its error to itself. The person sees nothing, and a check passes although something broke. Use Dispatcher.BeginInvoke for a later moment, because
there an error comes out. Dispatcher.InvokeAsync puts it into a task. Before you add a place here, make sure that the work itself says what went wrong.
"""
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
WORK = 'begins work that nobody waits for'
KINDS = {
    'starts a program': (r'Process\.Start|new ProcessStartInfo', {
        'AdministratorProgram.cs': 'the program with the rights of an administrator, after a question of Windows',
        'AppStart.cs': 'the text file with a fault, when the person presses its button',
        'Outside.cs': 'a folder or a page that the application opens'}),
    'writes into the registry': (r'\b(?:Create|Delete)SubKey\w*\(|DeleteValue\(|\bRegistry\.SetValue\(|\bRegistryValueKind\.', {
        'OpenWith.cs': 'the entry in Open with, when the person turns it on or off, and its path after the folder was moved',
        'StartWithWindows.cs': 'the start with Windows, when the person turns it on or off, and its path after the folder was moved',
        'WindowsMessages.cs': 'the messages of Windows, when the person turns them on or off, and their path after the folder was moved'}),
    'writes or deletes a file': (r'\bFile\.(?:Write|Create|Move|Delete|Copy|Append|Replace|OpenWrite)|FileMode\.(?:Create|OpenOrCreate|Append)|\bDirectory\.(?:Create|Delete|Move)', {
        'AppData.cs': 'settings, log and lock in the folder of the application',
        'LogView.cs': 'the output, in the file that the person chose',
        'SettingsPage.cs': 'the folder of the application, before its button opens it',
        'SupportFile.cs': 'the file for a report, in the place that the person chose',
        'WindowsMessages.cs': 'the picture of a message, in the folder of the application'}),
    'writes to the clipboard': (r'\bClipboard\.Set|SetClipboardData', {
        'AppStart.cs': 'a fault, when the person presses Copy',
        'LogView.cs': 'the output, when the person presses Copy',
        'RecordList.cs': 'the ticked or chosen rows, when the person copies them',
        'SafeClipboard.cs': 'a secret, which leaves the clipboard after a time'}),
    WORK: (r'\.InvokeAsync\(|_ = Task\.|^\s*Task\.Run\(|void .*=> Task\.Run\(', {
        'AdministratorConnection.cs': 'the wish to stop, for a program that may have ended already',
        'AdministratorProgram.cs': 'watching for the end of the program that was started',
        'AppData.cs': 'the settings are written a moment later, and a notice says when that fails',
        'AppStart.cs': 'getting ready for the first window, which meets the same trouble itself, waiting for a second start, and the entries of Windows after the folder was moved, which writes its error into the log',
        'ContentPicker.cs': 'reading a folder, which shows its error in the list',
        'Field.cs': 'the check of a field, which shows its error below it',
        'Job.cs': 'the work of a job, which ends as failed',
        'Question.cs': 'a question from another thread, and whoever asks waits for the answer',
        'Refresher.cs': 'a look at how things are, which shows its error as a notice'}),
    'goes to the network': (r'\b(?:HttpClient|WebRequest|TcpClient|TcpListener|UdpClient|WebSocket|Ping)\b|\bnew Socket\(|\bDns\.', {}),
}


def code(path):
    """The lines without remarks."""
    text = re.sub(r'/\*.*?\*/', lambda found: '\n' * found[0].count('\n'), path.read_text(encoding='utf-8'), flags=re.S)
    return [re.sub(r'(?<![:"])//.*', '', line) for line in text.splitlines()]


problems, files = [], sorted(ROOT.glob('JSY.Desktop.Wpf/**/*.cs')) + sorted(ROOT.glob('JSY.Desktop.Administrator/**/*.cs'))
files = [path for path in files if not {'bin', 'obj'} & set(path.parts)]
# Work of the library itself has a name, and "_ =" before that name says that nobody waits for it. A command may run that way, because it shows its error where the person is.
names = {name for path in files for name in re.findall(r'\basync Task(?:<[^>]+>)? (\w+)\(', '\n'.join(code(path)))} - {'Run'}
KINDS[WORK] = (rf'{KINDS[WORK][0]}|_ = (?:[\w.]+\.)?(?:{"|".join(sorted(names))})\(', KINDS[WORK][1])
for kind, (pattern, known) in KINDS.items():
    found = {}
    for path in files:
        for number, line in enumerate(code(path), 1):
            if re.search(pattern, line):
                found.setdefault(path.name, []).append(number)
    problems += [f'{name}:{lines[0]} {kind}, and nobody decided that' for name, lines in found.items() if name not in known]
    problems += [f'{name} no longer {kind}. Take it out of this list' for name in known if name not in found]
if problems:
    sys.exit('\n'.join(problems))
print(f'{len(files)} files reach outside their window and begin work on their own only in the {len({name for _, known in KINDS.values() for name in known})} parts that are made for it.')
