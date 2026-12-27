#!/usr/bin/env python3
"""Compare the controls with Values.json. Runs on any system and needs only Python.

Values.json is this project's copy of the values that JSY CSS uses too. After a change there, this check
names every default, text size, corner and colour that no longer fits. The Live test checks the running controls.
With --write it first sets the default colours in Controls.xaml to those of the file.
"""
import json
import pathlib
import re
import sys
import xml.etree.ElementTree as ElementTree

LIBRARY = pathlib.Path(__file__).resolve().parent.parent / 'JSY.Desktop.Wpf'
X = '{http://schemas.microsoft.com/winfx/2006/xaml}'
WPF = '{http://schemas.microsoft.com/winfx/2006/xaml/presentation}'
VALUES = json.loads((LIBRARY / 'Values.json').read_text())
THEME = (LIBRARY / 'Theme.cs').read_text()
problems = []


def expect(name, found, wanted):
    if found != wanted:
        problems.append(f'{name} is {found}, not {wanted}')


def tint(colour, part):
    return f'#{round(255 * part):02x}{colour[1:]}'


# The defaults in Controls.xaml are light, Rust and compact.
SHEET = (LIBRARY / 'Controls.xaml').read_text(encoding='utf-8')
sheet = ElementTree.parse(LIBRARY / 'Controls.xaml').getroot()
light, rust = VALUES['colour']['light'], VALUES['accent']['rust']
hover, pressed = (float(re.search(name + r' = (\.\d+)', THEME)[1]) for name in ('Hover', 'Pressed'))
backdrop = re.fullmatch(r'rgba\((\d+),(\d+),(\d+),([\d.]+)\)', light['backdrop'])
wanted = {name: value for name, value in light.items() if name != 'backdrop'} | {
    'backdrop': tint('#' + ''.join(f'{int(part):02x}' for part in backdrop.groups()[:3]), float(backdrop[4])),
    'accent': rust['light'], 'on-accent': rust['on_light'], 'accent-soft': rust['soft_light'],
    'disabled': light['text-muted'], 'disabled-line': light['border'], 'disabled-edge': light['border'], 'ring': light['border'], 'track': light['border'],
    'hover': tint(light['text'], hover), 'pressed': tint(light['text'], pressed),
    'button': light[VALUES['button']['second_light']['fill']], 'button-line': VALUES['button']['second_light']['line'],
    'button-hover': tint(light['text'], hover), 'button-pressed': tint(light['text'], pressed),
    'button-off': tint(light['text'], VALUES['button']['disabled_percent'] / 100),
    'chosen': tint(rust['light'], VALUES['chosen']['light_percent'] / 100),
    'hover-filled': tint('#000000', 2 * hover), 'pressed-filled': tint('#000000', 2 * pressed)}
if '--write' in sys.argv[1:]:
    for name, value in wanted.items():
        SHEET = re.sub(rf'(<SolidColorBrush x:Key="{name}" Color=")[^"]*', rf'\g<1>{value}', SHEET)
    (LIBRARY / 'Controls.xaml').write_text(SHEET, encoding='utf-8')
    sheet = ElementTree.fromstring(SHEET)
brushes = {brush.get(X + 'Key'): brush.get('Color') for brush in sheet.findall(WPF + 'SolidColorBrush')}
for name, value in wanted.items():
    expect(f'Controls.xaml: {name}', brushes.get(name), value)
for name in brushes.keys() - wanted.keys():
    expect(f'Controls.xaml: {name}', brushes[name], 'Transparent')

compact = VALUES['density']['compact']
sizes = {'target': compact['control']} | {name: compact[name] for name in ('row', 'gap', 'inset', 'inline', 'section', 'sheet')}
sizes |= {f'space-{size}': size for size in VALUES['space']}
sizes['symbol-shade'] = .16  # How strongly the inside of a symbol is filled in the approved pictures.
doubles = {item.get(X + 'Key'): float(item.text) for item in sheet if item.tag.endswith('}Double')}
expect('Controls.xaml: sizes', doubles, {name: float(size) for name, size in sizes.items()})
corners = {name: size for name, size in VALUES['corner'].items() if name != 'round'}  # A round end is half the thickness here.
found = {item.get(X + 'Key'): float(item.text) for item in sheet.findall(WPF + 'CornerRadius')}
expect('Controls.xaml: corners', found, {f'corner-{name}': float(size) for name, size in corners.items()})

styles = {style.get(X + 'Key'): style for style in sheet.findall(WPF + 'Style')}
steps = VALUES['type']['steps']
for name, step in {'TitleText': 'title', 'HeadingText': 'heading', 'LeadText': 'lead', 'BodyText': 'body', 'SmallText': 'small'}.items():
    setters = {setter.get('Property'): setter.get('Value') for setter in styles[name].findall(WPF + 'Setter')}
    expect(f'Controls.xaml: {name}', [float(setters['FontSize']), float(setters['LineHeight'])], [float(size) for size in steps[step][:2]])



def light_of(colour):
    parts = [int(colour[at:at + 2], 16) / 255 for at in (1, 3, 5)]
    parts = [part / 12.92 if part <= .04045 else ((part + .055) / 1.055) ** 2.4 for part in parts]
    return .2126 * parts[0] + .7152 * parts[1] + .0722 * parts[2]


def contrast(one, other):
    dark, bright = sorted((light_of(one), light_of(other)))
    return (bright + .05) / (dark + .05)


# On white the second button is known by its line. It shows on every light ground, and the line of a field stays clearly stronger.
line = VALUES['button']['second_light']['line']
grounds = {name: value for name, value in light.items() if name in ('canvas', 'raised', 'surface') or name.endswith('-soft')} | {f'{name} soft': accent['soft_light'] for name, accent in VALUES['accent'].items()}
for name, ground in grounds.items():
    if contrast(line, ground) < 1.9:
        problems.append(f'The line of the second button is lost on {name}: {contrast(line, ground):.2f} to 1')
    if contrast(light['border-strong'], ground) < 1.5 * contrast(line, ground):
        problems.append(f'On {name} the line of the second button is as strong as the one of a field')

# The states are described in words. The code has the numbers.
for name, part in (('hover', hover), ('pressed', pressed)):
    expect(f'Theme.cs: {name}', f'{round(100 * part)} %', re.search(r'\d+ %', VALUES['state'][name])[0])
expect('Sheet.cs: corner', re.search(r'const double Corner = (\d+)', (LIBRARY / 'Sheet.cs').read_text())[1], str(VALUES['corner']['panel']))
accents = re.search(r'enum Accent \{(.*?)\}', THEME)[1]
expect('Theme.cs: app colours', sorted(name.strip().lower() for name in accents.split(',')), sorted(VALUES['accent']))

# The compiler does not see the names of code that a style uses. A wrong one stops every application at its start.
code = {}
for path in LIBRARY.glob('*.cs'):
    for part in re.split(r'(?=^(?:public|internal)[^\n]* class )', path.read_text(), flags=re.M)[1:]:
        code[re.search(r' class (\w+)', part)[1]] = part
for path in sorted(LIBRARY.glob('*.xaml')):
    for static, owner, member in set(re.findall(r'(x:Static |Member=")?jsy:(\w+)\.(\w+)', path.read_text())):
        wanted_code = rf'\bstatic [^\n]*\b{member}\b' if static else rf'\b{member}Property\b'
        if not re.search(wanted_code, code.get(owner, '')):
            problems.append(f'{path.name}: the code has no {owner}.{member}')

# Anything else in the controls: only sizes from the file, no colour of its own and no unknown name.
texts = {float(step[0]) for step in steps.values()}
round_ends = {1.0, 1.5, 2.0, 3.0, 6.0, 10.0, 11.0}  # Half the thickness of a bar, a line, a grip, the lane of a scroll bar, a round mark or a switch.
allowed = {float(size) for size in corners.values()} | {corners['control'] + 4.0} | round_ends
keys = {item.get(X + 'Key') for item in sheet}
for path in sorted(LIBRARY.glob('*.xaml')):
    for element in ElementTree.parse(path).getroot().iter():
        name = element.get('Property', '')
        for attribute, value in list(element.attrib.items()) + ([(name, element.get('Value') or '')] if element.tag == WPF + 'Setter' else []):
            place = f'{path.name}: {attribute} {value}'
            if attribute == 'FontWeight' and value not in ('SemiBold', 'Normal'):
                problems.append(place)
            if attribute == 'FontSize' and not value.startswith('{') and float(value) not in texts:
                problems.append(place)
            if attribute in ('CornerRadius', 'RadiusX', 'RadiusY') and not value.startswith('{') and float(value) not in allowed:
                problems.append(place)
            if re.fullmatch(r'#[0-9a-fA-F]{3,8}', value) and element.tag not in (WPF + 'SolidColorBrush', WPF + 'DropShadowEffect'):
                problems.append(place)
            if re.search('(Brush|Background|Foreground|^Fill|Stroke)$', attribute) and value[:1] not in ('{', 'M', '') and value != 'Transparent':
                problems.append(place)
            problems += [f'{path.name}: there is no "{key}"' for key in re.findall(r'\{DynamicResource ([\w-]+)\}', value) if key not in keys]
for path in sorted(LIBRARY.glob('*.cs')):
    code = path.read_text()
    problems += [f'{path.name}: text size {size}' for size in re.findall(r'FontSize ?= ?([\d.]+)', code) if float(size) not in texts]
    problems += [f'{path.name}: text weight {weight}' for weight in re.findall(r'FontWeights\.(\w+)', code) if weight not in ('SemiBold', 'Normal')]
    for corner in re.findall(r'new CornerRadius\(([^()]*)\)', code):
        problems += [f'{path.name}: corner {size}' for size in re.findall(r'\d+(?:\.\d+)?', corner) if float(size) not in allowed | {0.0}]
    # On a slow computer that only draws, nothing at this priority ever has its turn. Clocks.cs says what to use.
    if path.name != 'Clocks.cs' and re.search(r'DispatcherPriority\.(Background|ContextIdle|ApplicationIdle|SystemIdle)|new DispatcherTimer(\(\)| \{)|DispatcherTimer\?? \w+ = new\(\)', code):
        problems.append(f'{path.name}: a clock or a late step that a slow computer leaves out')
    if code.count('RepeatBehavior.Forever') != code.count('SetDesiredFrameRate'):
        problems.append(f'{path.name}: an endless movement without a limit of pictures')
    # A phone reads a code only in black on white, and a printer has white paper.
    if path.name in ('QrFrame.cs', 'PaperPage.cs'):
        code = code.replace('Brushes.White', '').replace('Brushes.Black', '')
    if path.name != 'Theme.cs':
        problems += [f'{path.name}: fixed colour {colour}' for colour in re.findall(r'Color\.From\w+|(?<!System)Colors\.(?!Transparent)\w+|Brushes\.(?!Transparent)\w+|"#[0-9a-fA-F]{6}"', code)]
        problems += [f'{path.name}: there is no "{key}"' for key in re.findall(r'SetResourceReference\([\w.]+, ?"([^"]+)"\)', code) if key not in keys]

print('\n'.join(problems) or f'The controls fit Values.json: {len(brushes)} colours, {len(doubles)} sizes, {len(found)} corners.')
sys.exit(bool(problems))
