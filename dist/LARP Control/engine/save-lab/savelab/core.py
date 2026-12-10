"""Read, inspect and edit a copy of a decrypted GTA VI story save.

Every function takes the engine namespace from ``engine_loader.load_engine``; loading it is the caller's job.
"""

import hashlib
import json
import math
import os
import struct
import tempfile
from dataclasses import dataclass
from pathlib import Path

from savelab import completion, money, outfits, stats
from savelab.errors import LabError, call_engine, short_cause


PLAYERS = ('lucia', 'jason')
CHEAT_COUNT = 62
INPUT_LIMIT = 128 * 1024 * 1024
MAX_CHEAT_NAME = 100

PLAN_KEYS = ('cheats', 'allowBeforeEnding', 'character', 'money', 'moneyStacks', 'outfits', 'completion', 'stats',
             'advanced')
# Accepted by the schema, implemented by later releases; rejected while present. Every key is implemented now.
RESERVED_PLAN_KEYS = ()
CHARACTER_KEYS = ('maxAttributes', 'fullArmour', 'health', 'profiles')
# A vest the 'vest' edit added reads back as worn, or, from engine v1.54.0, as stored: kept in the inventory and worn
# from the wardrobe. Save Lab never sends 'wearVest', which upstream marks experimental.
VEST_ADDED = ('worn', 'stored')
# What inspect reports for a section the engine can't read (message id, shown as "Not available for this save").
SECTION_UNAVAILABLE = completion.SECTION_UNAVAILABLE
# The Cheats section of a save whose cheat table the engine can't read (challenges.read_cheats reports a problem, such
# as cheats_layout when Super Jump's unlock ID is missing): only Cheats is unavailable, every other edit still works.
CHEATS_UNAVAILABLE = 'cheats_unavailable'
# The autosave's story file as the user opens it: the decrypted file inside the sdimg_sce_sdmemory slot (upstream
# app.py inner_name). Lower case, compared with the opened file's name case-insensitively.
AUTOSAVE_STORY_FILE = 'memory.dat'


@dataclass(frozen=True)
class Story:
    path: Path
    data: bytes
    sha256: str
    unlocks: tuple


def read_file(path, limit):
    if not path.is_file():
        raise LabError('local_file')
    with path.open('rb') as stream:
        data = stream.read(limit + 1)
    if len(data) > limit:
        raise LabError('file_size')
    return data


def parse_story(data, engine):
    if len(data) < 16 or data[:4] != b'JSAV':
        raise LabError('jsav_required')
    count = sum(struct.unpack_from('<II', data, 8))
    offset = 16 + count * 20
    if count == 0 or offset > len(data):
        raise LabError('invalid_sections')
    required = {engine.challenges.SEC, engine.featurelib.STATS, engine.growth.SEC}
    sections = set()
    arrays = []
    id_key = engine.challenges.K_UNLOCK_IDS
    state_key = engine.challenges.K_UNLOCK_STATES
    for index in range(count):
        section, _, _, start, size = struct.unpack_from('<IIIII', data, 16 + index * 20)
        stop = start + size
        if size == 0 or start < offset or stop > len(data):
            raise LabError('section_overlaps')
        offset = stop
        doc = json.loads(data[start:stop])
        wrapper = doc.get(engine.featurelib.CODE) if isinstance(doc, dict) else None
        section_data = wrapper.get(f'$0x{section:08x}') if isinstance(wrapper, dict) else None
        if not isinstance(section_data, dict):
            continue
        if section in required and section in sections:
            raise LabError('duplicate_section')
        sections.add(section)
        if id_key not in section_data and state_key not in section_data:
            continue
        ids = unlock_values(section_data.get(id_key), 'int_array', -(1 << 31), (1 << 32) - 1)
        states = unlock_values(section_data.get(state_key), 'char_array', 0, 255)
        if len(ids) != len(states):
            raise LabError('unlock_lengths')
        arrays.append((section, tuple(zip(ids, states))))
    if not required <= sections or not arrays:
        raise LabError('missing_sections')
    return tuple(arrays)


def unlock_values(value, content_type, minimum, maximum):
    if not isinstance(value, dict) or value.get('$content') != content_type:
        raise LabError('unlock_structure')
    values = value.get('$data', [])
    if not isinstance(values, list) or any(type(v) is not int or not minimum <= v <= maximum for v in values):
        raise LabError('unlock_range')
    return values


def cheats_or_none(data, engine):
    """The engine's cheat state, checked, or None when the engine reports a problem with this save's cheat table. A
    table it reads but that doesn't hold CHEAT_COUNT distinct cheats and the story flag is still refused."""
    state = call_engine(engine.challenges.read_cheats, data)
    if state['problem']:
        return None
    if len(state['cheats']) != CHEAT_COUNT or not state['storyFlag']:
        raise LabError('cheat_structure')
    ids = [int(cheat['id'], 16) for cheat in state['cheats']]
    if len(set(ids)) != CHEAT_COUNT or int(state['storyFlag']['id'], 16) in ids:
        raise LabError('duplicate_cheats')
    return state


def read_cheats(data, engine):
    """The checked cheat state; a cheat table the engine can't read is refused (cheat_structure)."""
    state = cheats_or_none(data, engine)
    if state is None:
        raise LabError('cheat_structure')
    return state


def open_story(path, engine):
    """Read a story save and check its unlock arrays and cheats before anything else uses it. A cheat table the engine
    can't read leaves the save open, with Cheats unavailable."""
    data = read_file(path, INPUT_LIMIT)
    unlocks = parse_story(data, engine)
    cheats_or_none(data, engine)
    return Story(path=path, data=data, sha256=hashlib.sha256(data).hexdigest(), unlocks=unlocks)


def isolated(reader, *args):
    """One section of the inspect report. A section the engine can't read (an early-story save, say) becomes
    {'available': False, 'reason': 'section_unavailable', 'detail': <short cause>} and the rest of the report still
    works."""
    try:
        return reader(*args)
    except (LabError, LookupError, TypeError, ValueError, AttributeError) as error:
        return {'available': False, 'reason': SECTION_UNAVAILABLE, 'detail': short_cause(error)}


def read_players(data, engine):
    return {
        character['key']: {'profile': character['profile'], 'skills': character['skills']}
        for character in call_engine(engine.player.read, data)['characters']
    }


def cheats_section(cheats, list_cheats):
    if cheats is None:
        return {'available': False, 'reason': CHEATS_UNAVAILABLE}
    section = {
        'unlocked': cheats['unlocked'],
        'known': CHEAT_COUNT,
        'completed_trackers': sum(c['trackerDone'] for c in cheats['cheats']),
        'before_ending': cheats['storyFlag']['set'],
    }
    if list_cheats:
        section['entries'] = [{k: row[k] for k in ('id', 'name', 'unlocked', 'condition') if k in row}
                              for row in cheats['cheats']]
    return section


def inspect(story, engine, list_cheats=False):
    data = story.data
    report = {
        'sha256': story.sha256,
        'bytes': len(data),
        'players': isolated(read_players, data, engine),
        'capacities': isolated(call_engine, engine.growth.read, data),
        'levels': isolated(call_engine, engine.levels.read, data),
        'world': isolated(call_engine, engine.world.read, data),
        'cheats': cheats_section(cheats_or_none(data, engine), list_cheats),
    }
    report['money'] = isolated(money.read_money, data, engine)
    report['outfits'] = isolated(outfits.read_outfits, data, engine, lambda b: unlock_snapshot(b, engine))
    report['completion'] = isolated(completion.read_completion, data, engine)
    report['stats'] = isolated(stats.read_summary, data, engine)
    report['limits'] = engine_limits(engine)
    return report


def engine_limits(engine):
    """The ranges the engine accepts for the character edits, so the UI checks a value against the same range the
    plan's validation uses."""
    return {
        'profileMin': engine.player.PROFILE_MIN,
        'profileMax': engine.player.PROFILE_MAX,
        'healthMax': engine.world.HEALTH_MAX,
    }


def plan_object(value, key, allowed):
    if not isinstance(value, dict):
        raise LabError('plan_object', key=key)
    for name in value:
        if name not in allowed:
            raise LabError('plan_unknown_key', key=name if key == 'plan' else f'{key}.{name}')
    return dict(value)


def check_boolean(section, key, name):
    if key in section and type(section[key]) is not bool:
        raise LabError('boolean_option', name=name)


def check_range(section, key, name, low, high):
    if key not in section:
        return
    value = section[key]
    if type(value) not in (float, int) or not low <= value <= high or not math.isfinite(value):
        raise LabError('range_option', name=name, low=low, high=high)


def check_cheats(cheats):
    if cheats == 'all':
        return cheats
    if (not isinstance(cheats, list) or not 1 <= len(cheats) <= CHEAT_COUNT
            or any(not isinstance(name, str) or not 1 <= len(name.strip()) <= MAX_CHEAT_NAME for name in cheats)):
        raise LabError('cheat_count')
    return list(cheats)


def validate_plan(plan, engine):
    """Check an edit plan and return a new, validated copy of it.

    Schema (every key optional): cheats ('all' or names/IDs), allowBeforeEnding, character with
    maxAttributes, fullArmour, health and profiles {jason, lucia}, money ([{id, value}] or [{id, to: 'max'}]),
    moneyStacks, outfits ({lucia?: {add?: [ids], clear?: [slots]}, jason?: ...}; checked against the save by apply),
    completion ({parts: [part, ...] | 'tested'}), and stats ([{key, value}], experimental raw stat
    edits) with advanced, which must be true for any stats edit.
    """
    valid = plan_object(plan, 'plan', PLAN_KEYS + RESERVED_PLAN_KEYS)
    for key in RESERVED_PLAN_KEYS:
        if key in valid:
            raise LabError('plan_not_available', key=key)
    character = plan_object(valid.get('character', {}), 'character', CHARACTER_KEYS)
    profiles = plan_object(character.get('profiles', {}), 'character.profiles', PLAYERS)

    check_boolean(valid, 'allowBeforeEnding', 'allowBeforeEnding')
    check_boolean(valid, 'moneyStacks', 'moneyStacks')
    check_boolean(valid, 'advanced', 'advanced')
    check_boolean(character, 'maxAttributes', 'character.maxAttributes')
    check_boolean(character, 'fullArmour', 'character.fullArmour')
    for who in PLAYERS:
        check_range(profiles, who, f'character.profiles.{who}', engine.player.PROFILE_MIN, engine.player.PROFILE_MAX)
    check_range(character, 'health', 'character.health', 1, engine.world.HEALTH_MAX)
    if 'cheats' in valid:
        valid['cheats'] = check_cheats(valid['cheats'])
    if 'money' in valid:
        valid['money'] = money.check_plan(valid['money'])
    if 'outfits' in valid:
        valid['outfits'] = outfits.check_shape(valid['outfits'])
    if 'completion' in valid:
        valid['completion'] = completion.check_plan(valid['completion'], engine)
    if 'stats' in valid:
        valid['stats'] = stats.check_plan(valid['stats'], engine)
        if valid['stats'] and valid.get('advanced') is not True:
            raise LabError('advanced_required')

    if valid.get('allowBeforeEnding') and 'cheats' not in valid:
        raise LabError('before_ending_requires_cheats')
    if not ('cheats' in valid or valid.get('money') or outfits.has_edits(valid.get('outfits'))
            or valid.get('completion', {}).get('parts') or valid.get('stats') or character.get('maxAttributes')
            or character.get('fullArmour') or 'health' in character or profiles):
        raise LabError('no_edits')
    if 'profiles' in character:
        character['profiles'] = profiles
    if 'character' in valid:
        valid['character'] = character
    return valid


def build_world(data, character, engine):
    edit = {}
    if character.get('maxAttributes'):
        edit['growth'] = {who: dict.fromkeys(engine.growth.CAPACITY, engine.growth.MAX) for who in PLAYERS}
        edit['levels'] = {who: dict(engine.levels.CHAR_MAX[who]) for who in PLAYERS}
        for who in PLAYERS:
            edit[who] = {'skills': engine.player.SKILL_MAX, 'meter': 'full'}
    profiles = character.get('profiles', {})
    for who in PLAYERS:
        if who in profiles:
            edit.setdefault(who, {})['profile'] = profiles[who]
    if 'health' in character:
        edit['health'] = character['health']
    if character.get('fullArmour'):
        edit['armour'] = 'full'
        for who in call_engine(engine.player.read, data)['characters']:
            if who['vest']['state'] == 'can_add':
                edit.setdefault(who['key'], {})['vest'] = True
    return edit


def verify_world(data, edit, engine):
    if any(who in edit for who in PLAYERS):
        players = {p['key']: p for p in call_engine(engine.player.read, data)['characters']}
        for who in PLAYERS:
            wanted = edit.get(who, {})
            if 'profile' in wanted:
                target = float(engine.player.profile_token(wanted['profile']))
                if players[who]['profile'] != target:
                    raise LabError('profile_mismatch', who=who)
            if wanted.get('meter') == 'full' and players[who]['meter'] < engine.player.METER_FULL:
                raise LabError('incomplete_meter', who=who)
            if wanted.get('vest') and players[who]['vest']['state'] not in VEST_ADDED:
                raise LabError('missing_vest', who=who)
            if 'skills' in wanted:
                actual = players[who]['skills']
                if not actual or min(actual) < wanted['skills']:
                    raise LabError('skill_mismatch', who=who)
    for module, name, column, flag in (
        (engine.growth, 'growth', 'capacities', 'consistent'),
        (engine.levels, 'levels', 'levels', 'stat'),
    ):
        if name not in edit:
            continue
        result = call_engine(module.read, data)
        if result['problem']:
            raise LabError('attribute_verification', name=name)
        actual = {character['key']: character[column] for character in result['characters']}
        for who, attrs in edit[name].items():
            for key, target in attrs.items():
                entry = actual[who][key]
                if entry['value'] != target or entry[flag] != (True if flag == 'consistent' else target):
                    raise LabError('attribute_mismatch', key=key, who=who)
    if 'health' in edit or 'armour' in edit:
        world = call_engine(engine.world.read, data)
        if 'health' in edit and not math.isclose(world['health'], edit['health'], abs_tol=0.000001):
            raise LabError('health_mismatch')
        if 'armour' in edit and world['armour'] < world['armourMax']:
            raise LabError('incomplete_armour')


def select_cheats(cheats, picks):
    by_name = {}
    for row in cheats['cheats']:
        by_name[row['id'].lower().removeprefix('0x')] = row['id']
        if 'name' in row:
            by_name[row['name'].casefold()] = row['id']
    chosen = []
    for pick in picks:
        key = pick.strip().casefold().removeprefix('0x')
        if key not in by_name:
            raise LabError('unknown_cheat', pick=pick)
        chosen.append(by_name[key])
    return list(dict.fromkeys(chosen))


def raised_unlocks(unlocks, targets, mask):
    """A copy of parsed unlock lists with the mask bit set on every entry whose (32-bit) id is in targets."""
    return tuple(
        (section, tuple((key, state | mask if key & 0xffffffff in targets else state) for key, state in values))
        for section, values in unlocks
    )


def only_raised(before, after, targets, mask):
    """True when after holds the same lists, ids and order as before, and every state is as it was except that an
    entry whose (32-bit) id is in targets may have gained the mask bit (and nothing else)."""
    if [(section, [key for key, _ in values]) for section, values in before] != \
            [(section, [key for key, _ in values]) for section, values in after]:
        return False
    return all(
        new == old or (key & 0xffffffff in targets and new == old | mask)
        for (_, old_values), (_, new_values) in zip(before, after)
        for (key, old), (_, new) in zip(old_values, new_values)
    )


def apply_world(story, cheats, world, engine):
    result, log = call_engine(engine.savedit.apply, story.data, {'world': world})
    if parse_story(result, engine) != story.unlocks or cheats_or_none(result, engine) != cheats:
        raise LabError('character_changed_unlocks')
    verify_world(result, world, engine)
    return result, log


def apply_cheats(data, cheats, plan, engine):
    before_ending = plan.get('allowBeforeEnding', False)
    chosen = 'all' if plan['cheats'] == 'all' else select_cheats(cheats, plan['cheats'])
    result, log = call_engine(
        engine.challenges.apply_cheats, data, {'cheats': chosen, 'story_flag': before_ending},
    )
    targeted_cheats = {cheat['id'] for cheat in cheats['cheats'] if chosen == 'all' or cheat['id'] in chosen}
    targets = {int(identifier, 16) for identifier in targeted_cheats}
    if before_ending:
        targets.add(int(cheats['storyFlag']['id'], 16))
    # Compared with the unlocks this step starts from: a completion step may have raised activity entries.
    expected = raised_unlocks(parse_story(data, engine), targets, engine.challenges.UNLOCKED)
    if parse_story(result, engine) != expected:
        raise LabError('unexpected_unlocks')
    after = read_cheats(result, engine)
    original_cheats = {row['id']: row for row in cheats['cheats']}
    for row in after['cheats']:
        if row['id'] in targeted_cheats:
            if not (row['unlocked'] and row['trackerDone']):
                raise LabError('unlock_verification')
        elif row != original_cheats[row['id']]:
            raise LabError('unselected_cheat_changed')
    return result, log


def apply_money(data, story, cheats, plan, engine):
    """Set the plan's balances on top of data, check nothing else changed, and return (bytes, log, check)."""
    before = money.scan_items(data, engine)
    changes, targets = money.build_changes(before, plan['money'], plan.get('moneyStacks', False))
    result, log = call_engine(engine.savedit.apply, data, {'money': changes})
    if parse_story(result, engine) != story.unlocks or cheats_or_none(result, engine) != cheats:
        raise LabError('money_changed_unlocks')
    money.verify(money.scan_items(result, engine), before, targets)
    return result, log, (before, targets)


def unlock_snapshot(data, engine):
    """The unlock lists and the cheats, as every step compares them before and after its write."""
    return parse_story(data, engine), cheats_or_none(data, engine)


def apply_outfits(data, story, cheats, choice, engine):
    """Add and clear saved outfits on top of data (choice from outfits.check_plan), check that every outfit slot reads
    back as planned and that unlocks, cheats and balances are untouched, and return (bytes, log). An add's catalogue
    garments go into the character's inventory; no balance may move."""
    balances = isolated(money.scan_items, data, engine)
    result, log = call_engine(engine.savedit.apply, data, {'outfits': choice})
    if parse_story(result, engine) != story.unlocks or cheats_or_none(result, engine) != cheats:
        raise LabError('outfits_changed_unlocks')
    outfits.verify(data, result, choice, engine)
    if isinstance(balances, list):
        money.verify(money.scan_items(result, engine), balances, {})
    return result, log


def apply_completion(data, story, cheats, parts, engine, alone=False):
    """Complete whole parts on top of data, check the 100% figure and that unlocks, cheats and balances are untouched,
    and return (bytes, log). The one change allowed in the unlock lists is the one engine v1.54.0 makes for activities2
    lines sent at 'full': their own entries gain the unlocked bit (completion.raisable_unlocks); every other entry, the
    lists' ids and lengths, and the cheats stay exactly as they were. The tested preset skips parts this save can't
    read and logs them (completion_skipped); when it is the plan's only edit (alone) and no part is left, the plan is
    refused like one with no edits, rather than writing an unchanged copy."""
    parts, skipped = completion.resolve_parts(data, parts, engine)
    if not parts:
        if alone:
            raise LabError('no_edits')
        return data, completion.skipped_log(skipped)
    balances = isolated(money.scan_items, data, engine)
    result, log = completion.edit(data, parts, engine)
    raisable = completion.raisable_unlocks(parts, engine)
    if (not only_raised(story.unlocks, parse_story(result, engine), raisable, engine.challenges.UNLOCKED)
            or cheats_or_none(result, engine) != cheats):
        raise LabError('completion_changed_unlocks')
    completion.verify(data, result, parts, engine)
    if isinstance(balances, list):
        money.verify(money.scan_items(result, engine), balances, {})
    return result, [*completion.skipped_log(skipped), *log]


def apply_stats(data, entries, engine):
    """Set the plan's stat rows on top of data, check that unlocks, cheats and every other row are as they were, and
    return (bytes, log). Unlocks and cheats are compared with data, the bytes this step starts from."""
    unlocks, cheats = parse_story(data, engine), cheats_or_none(data, engine)
    before = stats.snapshot(data, engine)
    changes, targets = stats.build_changes(before, entries, engine, stats.money_bases(data, engine))
    result, log = call_engine(engine.savedit.apply, data, {'stats': changes})
    if parse_story(result, engine) != unlocks or cheats_or_none(result, engine) != cheats:
        raise LabError('stats_changed_unlocks')
    stats.verify(stats.snapshot(result, engine), before, targets, log)
    return result, log


def verify_earlier(result, world, money_check, outfits_check, engine):
    """After a step, the edits of the steps before it still read back: the character edits, the balances and the
    saved outfits (outfits_check is (the bytes the outfits step started from, its choice))."""
    verify_world(result, world, engine)
    if money_check:
        money.verify(money.scan_items(result, engine), *money_check)
    if outfits_check:
        outfits.verify(outfits_check[0], result, outfits_check[1], engine)


def apply(story, plan, engine):
    """Apply a plan to a copy of the story bytes, verify every written value, and return (bytes, log).

    Order: character, money, outfits, completion, cheats, then stats last, so an explicit stat edit is the value left
    in the save; each later step checks again that the earlier edits still read back. The outfits are checked against
    the save before anything is written (outfits.check_plan), since the engine skips an add that doesn't fit without an
    error. Cheats are compared before and after every step even on a save whose cheat table the engine can't read: it
    must stay unreadable, and a plan asking for cheats on it is refused (cheats_unavailable). An autosave the game
    couldn't read is refused last."""
    plan = validate_plan(plan, engine)
    cheats = cheats_or_none(story.data, engine)
    if 'cheats' in plan and cheats is None:
        raise LabError(CHEATS_UNAVAILABLE)
    choice = (outfits.check_plan(outfits.read_outfits(story.data, engine), plan['outfits'])
              if outfits.has_edits(plan.get('outfits')) else None)
    if choice:
        outfits.check_unlocks(story.data, choice, lambda b: unlock_snapshot(b, engine), engine)
    result = story.data
    log = []
    world = build_world(story.data, plan.get('character', {}), engine)
    if world:
        result, log = apply_world(story, cheats, world, engine)
    money_check = outfits_check = None
    if plan.get('money'):
        result, money_log, money_check = apply_money(result, story, cheats, plan, engine)
        log = [*log, *money_log]
        verify_earlier(result, world, None, None, engine)
    if choice:
        before_outfits = result
        result, outfits_log = apply_outfits(result, story, cheats, choice, engine)
        log = [*log, *outfits_log]
        verify_earlier(result, world, money_check, None, engine)
        outfits_check = (before_outfits, choice)
    parts = plan.get('completion', {}).get('parts')
    if parts:
        alone = not (world or plan.get('money') or choice or 'cheats' in plan or plan.get('stats'))
        result, completion_log = apply_completion(result, story, cheats, parts, engine, alone)
        log = [*log, *completion_log]
        verify_earlier(result, world, money_check, outfits_check, engine)
    if 'cheats' in plan:
        result, cheat_log = apply_cheats(result, cheats, plan, engine)
        log = [*log, *cheat_log]
        verify_earlier(result, world, money_check, outfits_check, engine)
    if plan.get('stats'):
        result, stats_log = apply_stats(result, plan['stats'], engine)
        log = [*log, *stats_log]
        verify_earlier(result, world, money_check, outfits_check, engine)
    check_autosave(story, result, engine)
    return result, log


def is_autosave(path, engine):
    """True for the autosave's story file: memory.dat, the decrypted file inside the autosave's slot, as upstream's app
    names it (app.py inner_name), or the slot's own name, savedit.AUTOSAVE_FILE (sdimg_sce_sdmemory). Case is
    ignored."""
    names = {AUTOSAVE_STORY_FILE, engine.savedit.AUTOSAVE_FILE.casefold()}
    return path.name.casefold() in names


def check_autosave(story, result, engine):
    """The game can't read an autosave longer than savedit.AUTOSAVE_MAX; upstream's app refuses one, and so does Save
    Lab, for a file opened as the autosave (is_autosave). A manual save slot has no such limit."""
    limit = engine.savedit.AUTOSAVE_MAX
    if is_autosave(story.path, engine) and len(result) > limit:
        raise LabError('autosave_too_big', size=len(result), max=limit)


def write_new_file(destination, data):
    if destination.exists() or destination.is_symlink():
        raise LabError('output_exists')
    parent = destination.parent.resolve(strict=True)
    fd, temporary = tempfile.mkstemp(prefix='.save-lab-', dir=parent)
    temporary = Path(temporary)
    linked = False
    try:
        with os.fdopen(fd, 'wb') as stream:
            stream.write(data)
            stream.flush()
            os.fsync(stream.fileno())
        # Publish completed bytes atomically. The link fails if another process
        # creates the output after the earlier existence check.
        try:
            os.link(temporary, parent / destination.name)
        except FileExistsError as error:
            raise LabError('output_exists') from error
        except OSError as error:
            raise LabError('output_filesystem') from error
        linked = True
    finally:
        try:
            temporary.unlink()
        except OSError:
            # Once linked, the save is written: a temporary name another program still holds (a virus scanner on
            # Windows) is left behind rather than reported as a failed save.
            if not linked:
                raise
