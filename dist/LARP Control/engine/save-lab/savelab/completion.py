"""100% completion: the game's checklist figure and the engine's Completion parts, each tested or experimental.

A plan asks for whole parts, ``{"parts": [part, ...]}`` or ``{"parts": "tested"}``. The "tested" preset means every
tested part this save can read: apply skips the others and logs each one as ``completion_skipped``, so an early-story
save can still use it (a plan with nothing else to do and no readable tested part is refused as ``no_edits``); a part
named in a list must be readable or the plan is refused. Each part is sent to the engine
with the "everything" choice Save Garage 1.54.0's own Completion tab sends for it (ui/app.js, ``pickEverything`` with
experiments off; Save Lab sends every line of a part, done or not): no part that Save Garage only offers as an experiment within a part (Bret's decks, book swaps,
magazine styles, cocaine flamingos, unverified compendium vehicles) is included.
"""

import copy
import math

from savelab.errors import LabError, call_engine, short_cause


# A part the engine can't read on this save is reported, and skipped by the tested preset, with this reason.
SECTION_UNAVAILABLE = 'section_unavailable'
# Confirmed on a PS5 in Save Garage 1.36.2's notes (gyms, discovery, meditation and fencing); every other part is
# experimental until the owner sees it work in game. With engine 1.54.0 these four parts still write the same section
# bytes as 1.36.2 did on every save probed (only the file's trailing padding differs, which upstream changed on purpose).
TESTED_PARTS = frozenset({'gyms', 'discovery', 'activities', 'fencing'})
PLAN_KEYS = ('parts',)
TESTED = 'tested'
# The engine module that reads each part, where its name differs from the part (engine app.completion_readers).
PART_MODULES = {'vehicles': 'vehicles_compendium', 'collectibles': 'collectibles2'}
# The overall figure is a float32 sum; Save Garage treats stored and computed within 2e-6 as in step (checklist.read).
FIGURE_TOLERANCE = 2e-6

ACTIVITY_LINES = ('videogames', 'races', 'racechallenges', 'shootingranges', 'pool', 'minigolf', 'drones')
ACTIVITY_FULL = frozenset({'videogames', 'races', 'shootingranges', 'drones'})
# ui/app.js FEAT_ALL, pickRob, pickColl, pickAct and pickComp, as pickEverything calls them with experiments off.
EVERYTHING = {
    'compendium': {'groups': ['animals', 'weapons']},
    'discovery': {'categories': 'all'},
    'challenges': {'categories': 'all'},
    'gyms': {'gyms': 'all'},
    'activities': {'spots': 'all', 'character': 'lucia'},
    'robberies': {'lines': ['bankjobs', 'paydayloans', 'smashngrabs', 'stickups', 'vaults', 'convenience'],
                  'vaults': 'large'},
    'fencing': {'lines': ['narcotics', 'jewelry', 'markedbills', 'vehicles'], 'character': 'lucia'},
    # 'full' for the lines the v1.54.0 engine marks verified, 'counter' for the inferred ones (pickAct).
    'activities2': {'lines': list(ACTIVITY_LINES),
                    'level': {line: 'full' if line in ACTIVITY_FULL else 'counter' for line in ACTIVITY_LINES},
                    'unverified_ok': False},
    'hoops': {'hoops': 'all', 'scored': True, 'county_counters': 'update'},
    'vehicles': {'count': 'min'},
    'collectibles': {'categories': ['cards', 'magazines', 'watches'], 'card_items': 'skip', 'watch_items': 'skip'},
}


def raisable_unlocks(parts, engine):
    """The unlock-list ids (32-bit) a completion edit of these parts may raise. In engine v1.54.0, 'full' on an
    activities2 line also raises that line's entries in the unlock lists (activities2.UNLOCKS, THE UNLOCK LISTS:
    state | 2), which is what opens those activities' menus in game. Only the lines Save Lab sends at 'full' count;
    every other part, and every other entry, must leave the unlock lists as they were."""
    if 'activities2' not in parts:
        return frozenset()
    levels = EVERYTHING['activities2']['level']
    module = engine.activities2
    names = {name for name, line in module.UNLOCKS if levels.get(line) == 'full'}
    return frozenset(key & 0xffffffff for key, name in module.UNLOCK_NAME.items() if name in names)


def risk_of(part):
    return 'tested' if part in TESTED_PARTS else 'experimental'


def part_problem(data, part, engine):
    """None when the engine can read this part of the save, otherwise a short cause; a reader that fails, or a part
    whose module the engine namespace doesn't have, makes only this part unavailable."""
    try:
        reader = getattr(engine, PART_MODULES.get(part, part)).read
        call_engine(reader, data)
    except (LabError, AttributeError) as error:
        return short_cause(error)
    return None


def part_available(data, part, engine):
    return part_problem(data, part, engine) is None


def part_status(data, part, engine):
    """{key, risk, available}, and the short cause as detail when the part is unavailable."""
    problem = part_problem(data, part, engine)
    status = {'key': part, 'risk': risk_of(part), 'available': problem is None}
    return status if problem is None else {**status, 'detail': problem}


def stored_figure(overall):
    """The 100% figure the game stores (as Save Garage shows it), or the one worked out from its lines when missing.
    'now' and 'after' both use it, so a part that completes no line leaves the figure exactly as it was."""
    return overall['computed'] if overall.get('stored') is None else overall['stored']


def read_checklist(data, engine):
    """The engine's 100% checklist for every part (parts=None), without its item cross-check (items=False), which
    reads every part's inventory items and is not part of the figure."""
    return call_engine(engine.checklist.read, data, None, False)


def figure(data, engine):
    return stored_figure(read_checklist(data, engine)['overall'])


def offered_parts(engine):
    """The engine's Completion parts Save Lab has an "everything" choice for, in the engine's order. Parts a newer
    engine adds (v1.54.0: tasks, gangs, sidemissions) are left out until Save Lab offers them."""
    return [part for part in engine.savedit.COMPLETION_PARTS if part in EVERYTHING]


def read_completion(data, engine):
    """{'now': float, 'lines': [{key, label, value, of, percent}], 'parts': [{key, risk, available, detail?}]}."""
    checklist = read_checklist(data, engine)
    return {
        'now': stored_figure(checklist['overall']),
        'lines': [{key: line.get(key) for key in ('key', 'label', 'value', 'of', 'percent')}
                  for line in checklist['lines']],
        'parts': [part_status(data, part, engine) for part in offered_parts(engine)],
    }


def check_plan(section, engine):
    """A new, validated copy of a plan's completion section: a list of parts in the engine's order, each once, or the
    "tested" preset as it is (resolve_parts expands it against the save)."""
    if not isinstance(section, dict):
        raise LabError('plan_object', key='completion')
    for name in section:
        if name not in PLAN_KEYS:
            raise LabError('plan_unknown_key', key=f'completion.{name}')
    known = engine.savedit.COMPLETION_PARTS
    parts = section.get('parts', [])
    if parts == TESTED:
        return {'parts': TESTED}
    if not isinstance(parts, list) or any(not isinstance(part, str) for part in parts):
        raise LabError('completion_parts')
    for part in parts:
        if part not in known or part not in EVERYTHING:
            raise LabError('unknown_completion_part', part=part)
    return {'parts': [part for part in known if part in parts]}


def resolve_parts(data, parts, engine):
    """(parts to apply, parts skipped) for a validated parts value: the "tested" preset becomes the tested parts this
    save can read, in the engine's order, and skips the rest; a list must name only readable parts."""
    if parts == TESTED:
        tested = [part for part in engine.savedit.COMPLETION_PARTS if part in TESTED_PARTS]
        readable = [part for part in tested if part_available(data, part, engine)]
        return readable, [part for part in tested if part not in readable]
    for part in parts:
        if not part_available(data, part, engine):
            raise LabError('completion_part_unavailable', part=part)
    return list(parts), []


def skipped_log(skipped):
    return [{'what': 'completion_skipped', 'part': part, 'reason': SECTION_UNAVAILABLE} for part in skipped]


def engine_edit(parts):
    return {'completion': {part: copy.deepcopy(EVERYTHING[part]) for part in parts}}


def edit(data, parts, engine):
    """Apply whole parts to a copy of the bytes in memory and return (bytes, log)."""
    return call_engine(engine.savedit.apply, data, engine_edit(parts))


def verify(before, after, parts, engine):
    """Every part reads back as complete: applying it again changes nothing (true of each part in the 1.36.2 engine,
    and checked on real saves for the 1.54.0 one).
    The figure the game will show is in step with its lines and has not gone down."""
    again, _ = edit(after, parts, engine)
    if again != after:
        raise LabError('completion_verification')
    old = figure(before, engine)
    overall = read_checklist(after, engine)['overall']
    stored, computed = overall.get('stored'), overall.get('computed')
    if (stored is None or computed is None or not math.isfinite(stored)
            or abs(stored - computed) > FIGURE_TOLERANCE or stored < old - FIGURE_TOLERANCE):
        raise LabError('completion_verification')


def preview_completion(data, plan, engine):
    """{'after': float}: the 100% figure after a whole plan's completion parts, worked out on the edited bytes; nothing
    is written. The plan is checked like any other (core.validate_plan), so a bare completion section is refused."""
    from savelab import core  # core imports this module, so it is only looked up here, once both are loaded

    section = core.validate_plan(plan, engine).get('completion', {})
    parts, _ = resolve_parts(data, section.get('parts', []), engine)
    if not parts:
        return {'after': figure(data, engine)}
    result, _ = edit(data, parts, engine)
    return {'after': figure(result, engine)}
