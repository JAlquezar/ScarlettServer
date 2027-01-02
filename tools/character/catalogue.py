"""Writes the lists of the resource "character" from the catalogues of ScarlettNet, that are in the repository of the launcher.

    python tools/character/catalogue.py ../ScarlettLauncher/native/ScarlettNet

The numbers of the clothes and the names of the bodies are facts of the build 1.0.2.1: see NOTICE.md.
"""
import json
import re
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parents[2] / 'src/ScarlettServer.Core/BaseResources/character/html'
# id of the catalogue: tab, part of the body that the camera shows, whether it can be taken off, and its name.
KINDS = [
    (0, 'face', 'face', 0, 'Hair', 'Peinado', 'Cabelo'), (1, 'face', 'face', 0, 'Hair colour', 'Color del pelo', 'Cor do cabelo'),
    (2, 'face', 'face', 1, 'Beard', 'Barba', 'Barba'), (3, 'face', 'face', 0, 'Beard colour', 'Color de la barba', 'Cor da barba'),
    (4, 'face', 'face', 0, 'Eyebrows', 'Cejas', 'Sobrancelhas'), (5, 'face', 'face', 1, 'Make-up', 'Maquillaje', 'Maquiagem'),
    (6, 'face', 'upper', 1, 'Tattoos', 'Tatuajes', 'Tatuagens'), (7, 'face', 'face', 1, 'Piercings', 'Piercings', 'Piercings'),
    (9, 'clothes', 'upper', 0, 'T-shirts', 'Camisetas', 'Camisetas'), (10, 'clothes', 'upper', 0, 'Shirts', 'Camisas', 'Camisas'),
    (11, 'clothes', 'upper', 0, 'Sweaters', 'Sudaderas', 'Moletons'), (12, 'clothes', 'upper', 0, 'Jackets', 'Chaquetas', 'Jaquetas'),
    (13, 'clothes', 'upper', 0, 'Dresses and swimwear', 'Vestidos y baño', 'Vestidos e banho'), (14, 'clothes', 'lower', 0, 'Trousers', 'Pantalones', 'Calças'),
    (15, 'clothes', 'lower', 0, 'Shorts and skirts', 'Cortos y faldas', 'Shorts e saias'), (16, 'clothes', 'lower', 0, 'Shoes', 'Calzado', 'Calçados'),
    (18, 'extras', 'face', 1, 'Hats', 'Gorras y sombreros', 'Bonés e chapéus'), (20, 'extras', 'face', 1, 'Glasses', 'Gafas', 'Óculos'),
    (19, 'extras', 'face', 1, 'Masks', 'Máscaras', 'Máscaras'), (21, 'extras', 'upper', 1, 'Necklaces', 'Collares', 'Colares'),
    (22, 'extras', 'upper', 1, 'Watches and jewellery', 'Relojes y joyas', 'Relógios e joias'), (23, 'extras', 'upper', 1, 'Gloves and bags', 'Guantes y mochilas', 'Luvas e mochilas'),
    (8, 'extras', 'face', 1, 'Grillz', 'Grillz', 'Grillz'), (24, 'extras', 'upper', 1, 'Vests', 'Chalecos', 'Coletes'),
]
GROUPS = [
    (3, 'Men of the street', 'Hombres de la calle', 'Homens da rua'), (4, 'Women of the street', 'Mujeres de la calle', 'Mulheres da rua'),
    (5, 'At work', 'Trabajadores', 'Trabalhadores'), (1, 'Police', 'Policías', 'Policiais'), (2, 'Gangs', 'Bandas', 'Gangues'),
    (0, 'Of the story', 'De la historia', 'Da história'), (6, 'Of the missions', 'De las misiones', 'Das missões'), (7, 'Animals', 'Animales', 'Animais'),
]
CUT = 28  # the catalogue has the names cut there


def clean(name):
    name = name.replace('\\"', '"')
    if len(name) >= CUT:
        name = name[:name.rfind(' ')]
    name = re.sub(r'\s*\(#\d*\)?$', '', name)
    if name.count('(') > name.count(')'):
        name = name[:name.rfind('(')]
    return name.replace('Ombr', 'Ombré').strip(" &-'")


def numbered(names):
    """The ones that are called the same, with a number."""
    times, out = {}, []
    for name in names:
        times[name] = times.get(name, 0) + 1
        out.append(name if times[name] == 1 else f'{name} {times[name]}')
    return out


def person(model):
    """a_f_y_aa_localnightlife_sexy_mixed_mid_00 -> Localnightlife sexy"""
    parts = model.split('_')
    keep = [p for p in parts if len(p) > 2 and not p.isdigit() and p not in ('mixed', 'high', 'mid', 'low', 'csc', 'css')] or [p for p in parts if not p.isdigit()]
    text = ' '.join(keep)
    return text[:1].upper() + text[1:]


def main():
    source = Path(sys.argv[1])
    wardrobe = re.findall(r'\{0x([0-9A-F]+)U, (\d+), (\d), "((?:[^"\\]|\\.)*)"\}', (source / 'WardrobeCatalog.h').read_text(encoding='utf-8'))
    bodies = re.findall(r'\{(\d), "([^"]+)", "[^"]+"\}', (source / 'PedCatalog.h').read_text(encoding='utf-8'))
    dump = lambda value: json.dumps(value, ensure_ascii=False, separators=(',', ':'))
    lines = ['// The clothes of the two leads and the bodies of the street (Apache-2.0). Written by tools/character/catalogue.py: change it there.', "'use strict';", '',
             '// number, tab, what the camera shows, whether it can be taken off, and its name', 'const KINDS = [']
    lines += ['  ' + dump([i, tab, zone, off, {'en': en, 'es': es, 'pt': pt}]) + ',' for i, tab, zone, off, en, es, pt in KINDS]
    lines += ['];', '', '// by kind and body: 1 him, 2 her', 'const PIECES = {']
    total = 0
    for kind in [k[0] for k in KINDS]:
        sides = []
        for body in '12':
            mine = [(int(h, 16), clean(name)) for h, cat, who, name in wardrobe if int(cat) == kind and who == body]
            mine = [[n, name] for (n, _), name in zip(mine, numbered(name for _, name in mine))]
            total += len(mine)
            sides.append(f'{body}:{dump(mine)}')
        lines.append(f'  {kind}: {{{",".join(sides)}}},')
    lines += ['};', '', "if (typeof module !== 'undefined') module.exports = { KINDS, PIECES };", '']
    (HERE / 'catalogue.js').write_text('\n'.join(lines), encoding='utf-8', newline='\n')

    lines = [lines[0], "'use strict';", '', '// the name of the group, and its bodies: model=name', 'const PEOPLE = [']
    for group, en, es, pt in GROUPS:
        models = [model for where, model in bodies if int(where) == group and 'nude' not in model]
        all_of_them = [f'{model}={name}' for model, name in zip(models, numbered(person(model) for model in models))]
        lines.append(f'  [{dump({"en": en, "es": es, "pt": pt})}, {dump("|".join(all_of_them))}{", true" if group == 7 else ""}],')
    lines += ['];', '']
    (HERE / 'people.js').write_text('\n'.join(lines), encoding='utf-8', newline='\n')
    print(total, 'clothes and', len(bodies), 'bodies')


main()
