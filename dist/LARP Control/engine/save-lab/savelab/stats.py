"""Every stat row in a story save, searchable, and the advanced stat edits.

A row's key is ``"<group>:<row>"``: the typed group in the engine's stats section (savedit.GROUP_TYPES) and the row's
index in it. Labels follow Save Garage 1.36.2's All stats browser (ui/app.js ``statIndex``): the game's own wording where
the game shows the stat, otherwise the engine's names for its base and qualifier, otherwise ``#<base index>``.

Raw stat edits are experimental, so a plan asks for them with ``advanced: true``. The engine keeps the game-wide total
(owner 0) equal to Lucía's plus Jason's, and the money-earned totals in step with their sources, and logs each such
change as ``stat_total``; every other row must read back exactly as it was.
"""

import math
import re

from savelab.errors import LabError, call_engine


OWNERS = ('story', 'lucia', 'jason')
TYPES = {'float': 'float', 'bool': 'bool'}  # every other engine type is a whole number
ENTRY_KEYS = ('key', 'value')
KEY_PATTERN = re.compile(r'(\$0x[0-9a-f]{8}):(0|[1-9][0-9]*)')
MAX_LIMIT = 500
DEFAULT_LIMIT = 100
# The engine writes floats with six decimals and treats values this close as the same (savedit._same).
FLOAT_TOLERANCE = 1e-6


def kind_of(engine_type):
    return TYPES.get(engine_type, 'int')


def same(kind, a, b):
    if kind == 'bool':
        return a is b
    if kind == 'float':
        return abs(float(a) - float(b)) <= max(FLOAT_TOLERANCE, abs(float(b)) * FLOAT_TOLERANCE)
    return type(a) is int and a == b


def read_rows(data, engine):
    """(groups, tables) from the engine's stats reader, given the stats section's text as the engine extracts it."""
    text = call_engine(engine.savedit.section, data, engine.money.SEC_STAT)
    return call_engine(engine.savedit.stat_rows, text)


def by_key(groups):
    """{key: {group, row, type, base, qual, owner, value}} for every row, protected (money) rows included."""
    return {
        f'{group}:{row}': {'group': group, 'row': row, 'type': columns['type'], 'base': columns['base'][row],
                           'qual': columns['qual'][row], 'owner': columns['owner'][row],
                           'value': columns['value'][row]}
        for group, columns in groups.items() for row in range(len(columns['value']))
    }


def snapshot(data, engine):
    return by_key(read_rows(data, engine)[0])


def protected_bases(tables, engine):
    """The base indexes of this save's money rows, found by name in its base table as the engine finds them
    (savedit.money_bases), so Save Lab protects exactly the rows the engine refuses to edit."""
    return call_engine(engine.savedit.money_bases, tables['base'])


def money_bases(data, engine):
    return protected_bases(read_rows(data, engine)[1], engine)


def is_protected(row, bases, engine):
    return engine.savedit.is_protected(row['group'], row['base'], bases)


def pretty(label):
    """The game's upper-case wording as a sentence, with the characters' names capitalised (ui/app.js pretty)."""
    text = label[:1] + label[1:].lower()
    return re.sub(r'\b(lucia|jason)\b', lambda match: match[1].capitalize(), text)


class Labeller:
    """Readable labels and owners for rows, from the engine's stat name tables."""

    def __init__(self, tables, engine):
        self.tables = tables
        self.names = call_engine(engine.savedit.table_names, tables)
        labels = engine.savedit.gamelabels
        self.game_labels = labels.GAME_LABELS
        self.qualifier_labels = labels.QUALIFIER_LABELS
        self.owner_labels = labels.OWNER_LABELS

    def qualifier(self, index):
        if index == 0:
            return ''
        label = self.qualifier_labels.get(self.tables['qual'][index])
        if label and label == label.upper():
            label = label.lower()
        return self.names['qual'][index] or label or f'#{index}'

    def game_label(self, row):
        key = (self.tables['base'][row['base']], self.tables['qual'][row['qual']], self.tables['owner'][row['owner']])
        label = self.game_labels.get(key)
        return pretty(label) if label else ''

    def name(self, row):
        base = self.names['base'][row['base']] or f"#{row['base']}"
        qualifier = self.qualifier(row['qual'])
        return f'{base}.{qualifier}' if qualifier else base

    def owner(self, index):
        if index < len(OWNERS):
            return OWNERS[index]
        return self.owner_labels.get(self.tables['owner'][index]) or self.names['owner'][index] or f'#{index}'

    def named(self, row):
        return bool(self.names['base'][row['base']] or (row['qual'] and self.names['qual'][row['qual']]))


def listed_rows(data, engine):
    """Every editable row, sorted like Save Garage's browser: rows the game shows first, then named, then by label."""
    groups, tables = read_rows(data, engine)
    labeller = Labeller(tables, engine)
    bases = protected_bases(tables, engine)
    rows = []
    for key, row in by_key(groups).items():
        if is_protected(row, bases, engine):
            continue
        game = labeller.game_label(row)
        label = game or labeller.name(row)
        rows.append(((not game, not labeller.named(row), label.casefold(), row['group'], row['row']), {
            'key': key, 'label': label, 'owner': labeller.owner(row['owner']), 'type': kind_of(row['type']),
            'value': row['value'],
        }))
    return [row for _, row in sorted(rows, key=lambda pair: pair[0])]


def check_page(query, offset, limit):
    if (not isinstance(query, str) or type(offset) is not int or offset < 0
            or type(limit) is not int or not 1 <= limit <= MAX_LIMIT):
        raise LabError('stats_page', limit=MAX_LIMIT)


def list_stats(data, engine, query='', offset=0, limit=DEFAULT_LIMIT):
    """{'total': matches, 'rows': [{key, label, owner, type, value}]}: the rows whose label or key contains query,
    ignoring case, from offset, at most limit of them. Money rows are left out: the Money tab manages them."""
    check_page(query, offset, limit)
    needle = query.strip().casefold()
    matches = [row for row in listed_rows(data, engine)
               if needle in row['label'].casefold() or needle in row['key'].casefold()]
    return {'total': len(matches), 'rows': matches[offset:offset + limit]}


def read_summary(data, engine):
    """What inspect reports: {'total': the number of editable stat rows}, counted without labelling them."""
    groups, tables = read_rows(data, engine)
    bases = protected_bases(tables, engine)
    return {'total': sum(not is_protected(row, bases, engine) for row in by_key(groups).values())}


def whole(limit):
    """A type limit as the message shows it: a whole number as an int (2147483647, not 2.14748e+09)."""
    return int(limit) if float(limit).is_integer() else limit


def check_value(key, value, engine_type, engine):
    kind = kind_of(engine_type)
    if kind == 'bool':
        if type(value) is not bool:
            raise LabError('stat_type', key=key, type=kind)
        return
    allowed = (int, float) if kind == 'float' else (int,)
    if type(value) not in allowed:
        raise LabError('stat_type', key=key, type=kind)
    low, high = engine.savedit.TYPE_RANGE[engine_type]
    # Compared as given: an int too big for a float (10**400) is simply out of range, not an OverflowError.
    if (type(value) is float and not math.isfinite(value)) or not low <= value <= high:
        raise LabError('stat_range', key=key, low=whole(low), high=whole(high))


def check_entry(index, entry, engine):
    if not isinstance(entry, dict):
        raise LabError('plan_object', key=f'stats[{index}]')
    for name in entry:
        if name not in ENTRY_KEYS:
            raise LabError('plan_unknown_key', key=f'stats[{index}].{name}')
    if not isinstance(entry.get('key'), str) or 'value' not in entry:
        raise LabError('stat_entry', index=index)
    match = KEY_PATTERN.fullmatch(entry['key'])
    if not match or match[1] not in engine.savedit.GROUP_TYPES:
        raise LabError('unknown_stat', key=entry['key'])
    check_value(entry['key'], entry['value'], engine.savedit.GROUP_TYPES[match[1]], engine)
    return dict(entry)


def check_plan(entries, engine):
    """A new, validated copy of a plan's stats list: [{key, value}], each key once, each value of its group's type."""
    if not isinstance(entries, list):
        raise LabError('stats_list')
    valid = [check_entry(index, entry, engine) for index, entry in enumerate(entries)]
    seen = set()
    for entry in valid:
        if entry['key'] in seen:
            raise LabError('duplicate_stat', key=entry['key'])
        seen.add(entry['key'])
    return valid


def build_changes(rows, entries, engine, bases):
    """Engine changes for savedit.apply's 'stats' list, and the value each changed key must read back as. A row sent
    with its current value is left out of both, as the engine leaves it out of its edits. bases are the save's money
    bases (money_bases): those rows are refused."""
    changes = []
    targets = {}
    for entry in entries:
        row = rows.get(entry['key'])
        if row is None:
            raise LabError('unknown_stat', key=entry['key'])
        if is_protected(row, bases, engine):
            raise LabError('stat_protected', key=entry['key'])
        if same(kind_of(row['type']), entry['value'], row['value']):
            continue  # the engine skips a row sent with its current value, and may still move it as a total
        changes.append({key: row[key] for key in ('group', 'row', 'base', 'qual', 'owner', 'value')}
                       | {'newValue': entry['value'], 'label': entry['key']})
        targets[entry['key']] = entry['value']
    return changes, targets


def logged_totals(log):
    """{key: value} for the totals the engine moved itself (savedit._apply_stats logs them as stat_total)."""
    return {f"{entry['group']}:{entry['row']}": entry['to'] for entry in log if entry.get('what') == 'stat_total'}


def verify(after, before, targets, log):
    """Every edited row reads back as asked, every total the engine logged as it logged it, every other row as it
    was; no row appears, disappears or changes name or owner."""
    if after.keys() != before.keys():
        raise LabError('stats_verification', key=next(iter(after.keys() ^ before.keys())))
    expected = {**logged_totals(log), **targets}
    for key, row in before.items():
        now = after[key]
        kind = kind_of(row['type'])
        if any(now[column] != row[column] for column in ('type', 'base', 'qual', 'owner')):
            raise LabError('stats_verification', key=key)
        if not same(kind, now['value'], expected.get(key, row['value'])):
            raise LabError('stats_verification', key=key)
