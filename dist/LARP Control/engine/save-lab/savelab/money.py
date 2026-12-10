"""Money in a story save: the bank (BuckMe checking), Family Savings and each character's cash.

Each balance goes up to what the game lets you spend (``max`` in Save Garage's ``money.scan``). For the bank that is
the limit of the save's BuckMe tier (``tier``, the highest of BuckMe's own boxes the save holds). A bank can hold more
than its limit (extra rows under BuckMe's own boxes, which the game doesn't spend): its real ``value`` is listed with
``aboveLimit``, and any new amount up to ``max`` is accepted. The bank can also take extra $85,000 stacks up to
``maxStacks``, but a player could not spend them in game, so a plan asks for them with ``moneyStacks: true``.
A balance of 0 is not stored in the save, so it is not listed and cannot be edited; nor is a bank row the engine marks
``empty`` (BuckMe's boxes with no money row). An account cannot go below ``min``: the money in its boxes of unknown
capacity, which the engine keeps as it is.
"""

from savelab.errors import LabError, call_engine


KINDS = ('bank', 'savings', 'cash')
# Bank and Family Savings are one account for the family; Save Garage reads it from Lucía's inventory.
SHARED_KINDS = ('bank', 'savings')
# Inventory n belongs to protagonist n (engine savedit.ammo, guns.CHARACTERS); other inventories are left alone.
OWNERS = ('lucia', 'jason')
LABELS = {'bank': 'Bank account', 'savings': 'Family Savings', 'cash': 'Cash'}
ENTRY_KEYS = ('id', 'value', 'to')
ZERO_NOT_STORED = 'zero_not_stored'


def owner_of(raw):
    return 'family' if raw['kind'] in SHARED_KINDS else OWNERS[raw['inv']]


def account_floor(engine, inventories, raw):
    """The least an account can be set to. The engine keeps money in boxes whose capacity it doesn't know and refuses
    a lower total (engine money._set_account); boxes of Family Savings under the bank (foreign) are emptied instead."""
    if raw['kind'] not in SHARED_KINDS:
        return 0
    boxes = engine.money._account(engine.money._inventory(inventories, raw['inv']), raw['kind']) or []
    return sum(box['qty'] for box in boxes if box['cap'] is None and not box['foreign'])


def floors(data, found, engine):
    entries, sections = engine.money._load(data)[:2]
    inventories = sections[engine.money._sec(entries, engine.money.SEC_INV)]
    return [account_floor(engine, inventories, raw) for raw in found]


def to_item(raw, floor):
    return {
        'id': f"{raw['inv']}:{raw['idx']}:{raw['kind']}",
        'kind': raw['kind'],
        'owner': owner_of(raw),
        'value': raw['value'],
        'min': floor,
        'max': raw['max'],
        'maxStacks': raw.get('maxStacks'),
        'tier': raw.get('tier') if raw['kind'] == 'bank' else None,
        'aboveLimit': raw['value'] > raw['max'],
        'inv': raw['inv'],
        'idx': raw['idx'],
    }


def scan_items(data, engine):
    """The editable balances with their engine row (inv, idx), bank first, then savings, then cash by character.
    A row the engine marks ``empty`` holds no money row to edit, so it is left out like a balance of 0."""
    found = [raw for raw in call_engine(engine.money.scan, data)['items']
             if raw['kind'] in KINDS and raw['inv'] in range(len(OWNERS)) and not raw.get('empty')]
    minimums = call_engine(floors, data, found, engine) if found else []
    items = [to_item(raw, floor) for raw, floor in zip(found, minimums)]
    return sorted(items, key=lambda item: (KINDS.index(item['kind']), item['inv'], item['idx']))


def public(item):
    return {key: item[key] for key in ('id', 'kind', 'owner', 'value', 'min', 'max', 'maxStacks', 'tier', 'aboveLimit')}


def read_money(data, engine):
    """{'items': [{id, kind, owner, value, min, max, maxStacks, tier, aboveLimit}], 'note': None | 'zero_not_stored'}.

    ``tier`` is the bank's BuckMe tier ('standard', 'silver', 'gold' or 'black'), None for every other balance.
    ``aboveLimit`` is True when a balance holds more than its ``max``; the value is never clamped."""
    items = [public(item) for item in scan_items(data, engine)]
    return {'items': items, 'note': None if items else ZERO_NOT_STORED}


def check_entry(index, entry):
    if not isinstance(entry, dict):
        raise LabError('plan_object', key=f'money[{index}]')
    for name in entry:
        if name not in ENTRY_KEYS:
            raise LabError('plan_unknown_key', key=f'money[{index}].{name}')
    has_value, has_to = 'value' in entry, 'to' in entry
    value = entry.get('value')
    if (not isinstance(entry.get('id'), str) or not entry['id'].strip() or has_value == has_to
            or (has_value and (type(value) is not int or value < 0)) or (has_to and entry['to'] != 'max')):
        raise LabError('money_entry', index=index)
    return dict(entry)


def check_plan(entries):
    """A new, validated copy of a plan's money list: [{id, value}] or [{id, to: 'max'}], each id once."""
    if not isinstance(entries, list):
        raise LabError('money_list')
    valid = [check_entry(index, entry) for index, entry in enumerate(entries)]
    seen = set()
    for entry in valid:
        if entry['id'] in seen:
            raise LabError('duplicate_money', id=entry['id'])
        seen.add(entry['id'])
    return valid


def account_key(item):
    """What identifies a balance across an edit. An account's first money row can move when the engine adds a row to
    one of its boxes (engine money.scan uses the first row as idx), so accounts are matched by inventory and kind."""
    if item['kind'] in SHARED_KINDS:
        return item['inv'], item['kind']
    return item['inv'], item['idx'], item['kind']


def ceiling(item, stacks):
    return item['maxStacks'] if stacks and item['maxStacks'] is not None else item['max']


def build_changes(items, entries, stacks):
    """Engine changes for savedit.apply's 'money' list, and the value each balance must read back as.

    The engine quietly writes an amount above the limit as the limit, and fails with a bare out_of_range below an
    account's minimum, so both are refused here first.
    """
    by_id = {item['id']: item for item in items}
    changes = []
    targets = {}
    for entry in entries:
        item = by_id.get(entry['id'])
        if item is None:
            raise LabError('unknown_money', id=entry['id'])
        limit = ceiling(item, stacks)
        target = limit if entry.get('to') == 'max' else entry['value']
        if target > limit:
            raise LabError('money_above_max', id=item['id'], max=limit)
        if target < item['min']:
            raise LabError('money_below_min', id=item['id'], min=item['min'])
        change = {'inv': item['inv'], 'idx': item['idx'], 'value': item['value'], 'newValue': target,
                  'label': LABELS[item['kind']]}
        if stacks and item['kind'] == 'bank':
            change['stacks'] = True
        changes.append(change)
        targets[account_key(item)] = target
    return changes, targets


def verify(after, before, targets):
    """Every balance reads back as asked, every other balance as it was, and no balance appears or disappears."""
    now = {account_key(item): item for item in after}
    was = {account_key(item): item for item in before}
    for key, item in was.items():
        if key not in now or now[key]['value'] != targets.get(key, item['value']):
            raise LabError('money_verification', id=item['id'])
    for key, item in now.items():
        if key not in was:
            raise LabError('money_verification', id=item['id'])
