"""Saved outfits: the bundled outfits Save Garage v1.54.0 marks tested on a PS5, added into a character's saved-outfit
slots, and saved outfits removed from them.

The game lists 10 of a character's 11 saved-outfit slots (the sixth, a1205245, is hidden) and at most 10 saved outfits
("10/10 outfits created"). Save Lab offers only the ``tested`` outfits that aren't story outfits, and places every add
itself (``place``): first into the truly empty listed slots in the save's order, then into leftovers (a name the game
left with no garments), then into slots the same plan clears (a replace). The engine skips an add that doesn't fit, or
one the save holds already, without an error, so a plan that adds more than the room is refused here, before the
engine runs, and every slot is read back after the edit.

Labels (CONTRIBUTING): the engine's notes record PS5 tests of adds of the tested outfits into empty slots, so only an
edit made of such adds is ``tested``; any removal, and any add into a leftover or a cleared slot, is ``experimental``.
The worn slot, the hidden slot and slots the engine doesn't know (``unknown``) are never offered for removal.

Unlock lists: an add puts the outfit's catalogue garments the character lacks into the inventory through items.apply,
which also runs weaponunlocks.after_edit: every garment or weapon variant a character owns that the unlock lists hold
at 0 goes to 15, the outfit's own and any other. Save Lab keeps every step's rule that the unlock lists read back
unchanged (docs/decisions.md), so the inspect report makes a dry run of each offered add that brings garments and
reports the ones that would change them as ``changes_unlocks``, and core.apply refuses such an add before anything is
written (outfit_changes_unlocks).
"""

from savelab.errors import LabError, call_engine


PLAYERS = ('lucia', 'jason')
OWNER_NAMES = {'lucia': 'Lucía', 'jason': 'Jason'}
PLAN_KEYS = ('add', 'clear')
SLOT_DIGITS = 8
# What read_outfits reports for a character the engine can't edit: its saved outfits (outfits_layout), or its
# inventory, where an add's catalogue garments go first (itemsProblem).
ITEMS_PROBLEM = 'items'
ROOM_KEYS = ('free', 'empty', 'leftovers', 'inUse', 'over')
# The report's state for an outfit whose add would also change the unlock lists (see the module notes).
CHANGES_UNLOCKS = 'changes_unlocks'
# The name the game gives an outfit a player saves (engine outfits.label_name).
DEFAULT_LABEL = 'Outfit'


def display_name(outfit):
    """An outfit as the preview names it: the game's own (English) name, then its variant's words, as upstream's page
    does, so two variants of one outfit read apart."""
    variant = outfit.get('variant')
    return f"{outfit['name']} ({variant.replace('_', ' ')})" if variant else outfit['name']


def outfit_state(outfit, room, blocked):
    if outfit['state'] == 'has':
        return 'has'
    if outfit['id'] in blocked:
        return CHANGES_UNLOCKS
    return 'add' if room['free'] > 0 else 'no_room'


def is_removable(entry):
    """Holds an outfit, is listed by the game, isn't worn and is one the engine knows."""
    return not entry['empty'] and entry['listed'] and not entry['worn'] and not entry['unknown']


def public_slot(entry, number):
    return {
        'slot': entry['slot'],
        'number': number,
        'outfit': entry['has'],
        'name': entry['labelName'],
        'empty': entry['empty'],
        'worn': entry['worn'],
        'leftover': entry['leftover'],
        'removable': is_removable(entry),
    }


def offered_outfits(raw):
    return [o for o in raw['outfits'] if o['tested'] and not o.get('story')]


def public_character(raw, limit, blocked=frozenset()):
    problem = raw['problem'] or (ITEMS_PROBLEM if raw['itemsProblem'] else None)
    character = {'key': raw['key'], 'name': raw['name'], 'problem': problem}
    if problem:
        return {**character, 'room': None, 'outfits': [], 'slots': []}
    room = {**{key: raw[key] for key in ROOM_KEYS}, 'limit': limit}
    # Numbered 1-10 as the game lists them (the hidden sixth slot skipped); the hidden slot and slots the engine
    # doesn't know are left out, since they are never offered.
    listed = [entry for entry in raw['outfitSlots'] if entry['listed']]
    return {
        **character,
        'room': room,
        'outfits': [{'id': o['id'], 'name': o['name'], 'variant': o['variant'],
                     'state': outfit_state(o, room, blocked), 'slot': o['at']} for o in offered_outfits(raw)],
        'slots': [public_slot(entry, number) for number, entry in enumerate(listed, 1) if not entry['unknown']],
    }


def brings_garments(outfit):
    """True when an add of this outfit puts catalogue garments into the inventory (items.apply), the one part of an
    add that can also change the unlock lists."""
    return any(garment['catalog'] and not garment['owned'] for garment in outfit['garments'])


def unlock_probe(data, engine, snapshot):
    """changes(who, edit) -> True when the engine's own write of that one character's outfits edit on data changes
    snapshot (the unlock lists and the cheats, as every step compares them). A dry run: the bytes are dropped. An
    edit the engine refuses counts as no change, so the save itself reports the refusal."""
    before = snapshot(data)

    def changes(who, edit):
        try:
            result, _ = call_engine(engine.savedit.apply, data, {'outfits': {who: edit}})
        except LabError:
            return False
        return snapshot(result) != before
    return changes


def single_add(outfit_id, slot, clear):
    return {'add': [outfit_id], 'clear': [slot] if clear else [], 'place': {outfit_id: slot}}


def trial_add(raw, outfit_id, limit):
    """The one-outfit edit the report's dry run tries: into the first vacant listed slot while there is room (truly
    empty first, as check_plan places it), else as a replace of the first removable slot; None when no plan could add
    it."""
    slots = [entry for entry in raw['outfitSlots'] if entry['listed'] and not entry['unknown']]
    vacant = [e for e in slots if e['empty'] and not e['leftover']] + [e for e in slots if e['leftover']]
    if raw['free'] > 0 and vacant:
        return single_add(outfit_id, vacant[0]['slot'], clear=False)
    removable = [entry['slot'] for entry in slots if is_removable(entry)]
    room = {**{key: raw[key] for key in ROOM_KEYS}, 'limit': limit}
    if removable and room_for(room, 1) > 0:
        return single_add(outfit_id, removable[0], clear=True)
    return None


def blocked_outfits(raw, limit, changes):
    """The ids of one character's offered outfits not held yet whose add alone would change the unlock lists."""
    if raw['problem'] or raw['itemsProblem']:
        return frozenset()
    blocked = set()
    for outfit in offered_outfits(raw):
        if outfit['state'] == 'has' or not brings_garments(outfit):
            continue
        trial = trial_add(raw, outfit['id'], limit)
        if trial and changes(raw['key'], trial):
            blocked.add(outfit['id'])
    return frozenset(blocked)


def read_outfits(data, engine, snapshot=None):
    """{'characters': [{key, name, problem, room, outfits, slots}]}, Lucía then Jason.

    ``problem`` is None, 'outfits_layout' or 'items'; a character with a problem has no room, outfits or slots.
    ``room``: {free, empty (listed vacant slots, leftovers included), leftovers, inUse (the hidden slot included),
    over, limit}. ``outfits``: the tested, non-story outfits, each {id, name, variant, state: 'has' | 'add' |
    'no_room' | 'changes_unlocks', slot: where the save holds it, or None}. ``slots``: the listed slots the engine
    knows, each {slot, number (1-10, as the game lists them), outfit, name, empty, worn, leftover, removable}.

    With snapshot (data -> the unlock lists and cheats), an outfit not held yet whose add alone would change them
    reads ``changes_unlocks``, whatever the room (a dry run of each add that brings garments, for the inspect report
    only). Without it no dry run is made, and such an outfit reads 'add' or 'no_room'."""
    raw = call_engine(engine.outfits.read, data)
    changes = unlock_probe(data, engine, snapshot) if snapshot else None
    return {'characters': [
        public_character(character, raw['limit'],
                         blocked_outfits(character, raw['limit'], changes) if changes else frozenset())
        for character in raw['characters']]}


def bad_list():
    return LabError('outfits_list')


def text_list(value):
    """A new copy of a list of distinct strings, or outfits_list."""
    if not isinstance(value, list) or any(not isinstance(item, str) for item in value) or len(set(value)) != len(value):
        raise bad_list()
    return list(value)


def check_shape(value):
    """A new, validated copy of a plan's outfits value: {'lucia'?: {'add'?: [ids], 'clear'?: [slots]}, 'jason'?:
    {...}}, every id and slot once. Where each add goes is Save Lab's choice, so a plan can't name it."""
    if not isinstance(value, dict) or any(who not in PLAYERS for who in value):
        raise bad_list()
    valid = {}
    for who, spec in value.items():
        if not isinstance(spec, dict) or any(key not in PLAN_KEYS for key in spec):
            raise bad_list()
        valid[who] = {key: text_list(spec[key]) for key in PLAN_KEYS if key in spec}
    return valid


def has_edits(value):
    """True when a checked outfits value adds or clears anything."""
    return any(spec.get('add') or spec.get('clear') for spec in (value or {}).values())


def slot_key(text):
    """A slot as the engine takes it: 8 hex digits, '0x' optional, any case -> lower-case digits."""
    return text.strip().lower().removeprefix('0x')


def room_for(room, cleared):
    """How many outfits fit when `cleared` slots that held one are emptied in the same plan: each adds a slot and
    frees one place of the limit (the engine's own rule: min(empty, limit - inUse), with the clears)."""
    return max(0, min(room['empty'] + cleared, room['limit'] - room['inUse'] + cleared))


def placement(character, adds, clears):
    """{outfit id: slot}: the adds, in the catalogue's order, into the truly empty listed slots in the save's order,
    then the leftovers, then the slots the plan clears."""
    slots = character['slots']
    empty = [s['slot'] for s in slots if s['empty'] and not s['leftover']]
    leftovers = [s['slot'] for s in slots if s['leftover']]
    cleared = [s['slot'] for s in slots if s['slot'] in clears]
    return dict(zip(adds, [*empty, *leftovers, *cleared]))


def check_adds(character, adds):
    """The adds in the catalogue's order; unknown_outfit for an id this character isn't offered, outfit_already_saved
    for one the save holds."""
    offered = {o['id']: o for o in character['outfits']}
    who = OWNER_NAMES[character['key']]
    for outfit_id in adds:
        if outfit_id not in offered:
            raise LabError('unknown_outfit', id=outfit_id, who=who)
        if offered[outfit_id]['state'] == 'has':
            raise LabError('outfit_already_saved', id=outfit_id, name=display_name(offered[outfit_id]), who=who)
    return [outfit_id for outfit_id in offered if outfit_id in adds]


def check_clears(character, clears):
    """The clears as slot keys in the save's order; outfit_slot_not_removable for a slot that isn't removable."""
    removable = {s['slot'] for s in character['slots'] if s['removable']}
    keys = [slot_key(slot) for slot in clears]
    for slot, key in zip(clears, keys):
        if key not in removable:
            raise LabError('outfit_slot_not_removable', slot=slot, who=OWNER_NAMES[character['key']])
    if len(set(keys)) != len(keys):
        raise bad_list()
    return [s['slot'] for s in character['slots'] if s['slot'] in keys]


def check_character(character, spec):
    adds = check_adds(character, spec.get('add', []))
    clears = check_clears(character, spec.get('clear', []))
    room = room_for(character['room'], len(clears)) if character['room'] else 0
    if len(adds) > room:
        raise LabError('outfit_no_room', who=OWNER_NAMES[character['key']], room=room, count=len(adds))
    return {'add': adds, 'clear': clears, 'place': placement(character, adds, clears)}


def plan_add(edit, outfit_id):
    """One add of a character's choice with all of the plan's clears: the room an add into a vacant slot has can
    depend on a clear elsewhere (the limit of 10 in use), so its dry run carries them all."""
    return {'add': [outfit_id], 'clear': edit['clear'], 'place': {outfit_id: edit['place'][outfit_id]}}


def check_unlocks(data, choice, snapshot, engine):
    """Refuse, before anything is written, an add of the choice whose engine write alone would change the unlock lists
    or the cheats (outfit_changes_unlocks, naming the outfits): the report's dry run, at the slot the plan gives it,
    with the plan's clears."""
    raw = {character['key']: character for character in call_engine(engine.outfits.read, data)['characters']}
    changes = unlock_probe(data, engine, snapshot)
    for who, edit in choice.items():
        by_id = {outfit['id']: outfit for outfit in raw[who]['outfits']}
        blocked = [by_id[outfit_id] for outfit_id in edit['add']
                   if brings_garments(by_id[outfit_id]) and changes(who, plan_add(edit, outfit_id))]
        if blocked:
            raise LabError('outfit_changes_unlocks', who=OWNER_NAMES[who],
                           names=', '.join(display_name(outfit) for outfit in blocked))


def check_plan(section, value):
    """The engine's choice for a plan's outfits value, checked against read_outfits' section:
    {who: {'add': [ids], 'clear': [slots], 'place': {id: slot}}} for each character the plan adds to or clears.

    Refused before the engine runs: a malformed value (outfits_list), an outfit this character isn't offered
    (unknown_outfit: untested, a story outfit, another character's, or any for a character with a problem), one the
    save holds (outfit_already_saved), a slot that isn't removable (outfit_slot_not_removable), and more adds than
    the room, counting the plan's own clears (outfit_no_room)."""
    value = check_shape(value)
    characters = {character['key']: character for character in section['characters']}
    return {who: check_character(characters[who], value[who]) for who in PLAYERS
            if who in value and has_edits({who: value[who]})}


def risk(choice, section):
    """'tested' when every edit is an add into a truly empty slot; any clear, or any add into a leftover or a cleared
    slot, makes the whole outfits edit 'experimental' (a control takes its riskiest part's label)."""
    characters = {character['key']: character for character in section['characters']}
    for who, edit in choice.items():
        truly_empty = {s['slot'] for s in characters[who]['slots'] if s['empty'] and not s['leftover']}
        if edit['clear'] or any(slot not in truly_empty for slot in edit['place'].values()):
            return 'experimental'
    return 'tested'


def slots_by_key(character):
    return {entry['slot']: entry for entry in character['outfitSlots'] or []}


def character_holds(before, after, edit):
    """True when one character's slots read back as planned: each add held at the slot its place names (an add with
    no place never holds), each cleared slot (one no add went into) empty, and every other slot exactly as it was."""
    if after['problem'] != before['problem']:
        return False
    was, now = slots_by_key(before), slots_by_key(after)
    if was.keys() != now.keys():
        return False
    places = edit.get('place', {})
    cleared = set(edit.get('clear', [])) - set(places.values())
    outfits = {outfit['id']: outfit for outfit in after['outfits']}
    for outfit_id in edit.get('add', []):
        slot, outfit = places.get(outfit_id), outfits.get(outfit_id)
        if slot not in now or outfit is None or outfit['state'] != 'has' or outfit['at'] != slot or now[slot]['empty']:
            return False
    for slot in cleared:
        if not now[slot]['empty'] or now[slot]['leftover'] or now[slot]['unknown']:
            return False
    return all(now[slot] == entry for slot, entry in was.items() if slot not in cleared and slot not in places.values())


def verify(before, after, choice, engine):
    """Read both characters' 11 slots back from the engine (the hidden and unknown ones included) and check them
    against the choice; outfits_verification otherwise. An add the engine skipped fails here."""
    was = call_engine(engine.outfits.read, before)['characters']
    now = call_engine(engine.outfits.read, after)['characters']
    if [c['key'] for c in was] != [c['key'] for c in now]:
        raise LabError('outfits_verification', who=', '.join(OWNER_NAMES.values()))
    for old, new in zip(was, now):
        if not character_holds(old, new, choice.get(old['key'], {})):
            raise LabError('outfits_verification', who=OWNER_NAMES.get(old['key'], old['key']))
