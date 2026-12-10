"""What a plan changes, for the editor's preview: [{label, from, to}], read from the save before and after the plan.

Rows follow the order core.apply edits in: character (the engine's own 'world' log lines), money, saved outfits (a
row per slot an add went into or a clear emptied), completion, cheats, then stats. Nothing here writes a file.
"""

from savelab import completion, core, money, outfits, stats
from savelab.i18n import translate


OWNER_NAMES = outfits.OWNER_NAMES


def row(label, before, after):
    return {'label': label, 'from': before, 'to': after}


def world_rows(log):
    """The character edits as the engine logs them (player, growth, levels and world log 'world' lines)."""
    return [row(entry['label'], entry['from'], entry['to']) for entry in log
            if entry.get('what') == 'world' and {'label', 'from', 'to'} <= entry.keys()]


def money_label(item, language):
    if item['kind'] == 'cash':
        return translate(language, 'change_cash', owner=OWNER_NAMES.get(item['owner'], item['owner']))
    return translate(language, f"change_{item['kind']}")


def money_rows(before, after, entries, engine, language):
    was = {item['id']: item for item in money.scan_items(before, engine)}
    now = {money.account_key(item): item for item in money.scan_items(after, engine)}
    return [row(money_label(was[entry['id']], language), was[entry['id']]['value'],
                now[money.account_key(was[entry['id']])]['value']) for entry in entries]


def slot_text(entry, offered, language):
    """What an outfit slot holds, as the preview says it: Empty, "Emptied by the game" for a leftover (a name the game
    left with no garments, so it holds no outfit), the outfit's name (with its variant), the game's own name for a
    player's outfit ("Outfit", in the preview's language), the name the game shows for the slot, else "Saved
    outfit"."""
    if entry['leftover']:
        return translate(language, 'change_outfit_leftover')
    if entry['empty']:
        return translate(language, 'change_outfit_empty')
    if entry['outfit'] in offered:
        return outfits.display_name(offered[entry['outfit']])
    if entry['name'] == outfits.DEFAULT_LABEL:
        return translate(language, 'change_outfit_default')
    return entry['name'] or translate(language, 'change_outfit_saved')


def outfit_rows(before, after, value, engine, language):
    """A row per slot the outfits edit touched, in the save's order: what it held before and what it holds now."""
    was = {c['key']: c for c in outfits.read_outfits(before, engine)['characters']}
    now = {c['key']: c for c in outfits.read_outfits(after, engine)['characters']}
    choice = outfits.check_plan({'characters': list(was.values())}, value)
    rows = []
    for who, edit in choice.items():
        touched = {*edit['clear'], *edit['place'].values()}
        offered = {o['id']: o for o in was[who]['outfits']}
        after_slots = {entry['slot']: entry for entry in now[who]['slots']}
        for entry in was[who]['slots']:
            if entry['slot'] in touched:
                label = translate(language, 'change_outfit_slot', number=entry['number'], owner=OWNER_NAMES[who])
                rows.append(row(label, slot_text(entry, offered, language),
                                slot_text(after_slots[entry['slot']], offered, language)))
    return rows


def cheat_rows(before, after, plan, engine, language):
    was, now = core.read_cheats(before, engine), core.read_cheats(after, engine)
    rows = [row(translate(language, 'change_cheats'), was['unlocked'], now['unlocked'])]
    if plan.get('allowBeforeEnding'):
        rows.append(row(translate(language, 'change_before_ending'), was['storyFlag']['set'], now['storyFlag']['set']))
    return rows


def stat_rows(before, after, entries, log, engine):
    """A row per stat the plan or the engine changed; a row sent with its current value, which the engine leaves as it
    is, is not a change."""
    was, now = stats.snapshot(before, engine), stats.snapshot(after, engine)
    labels = {listed['key']: listed['label'] for listed in stats.listed_rows(after, engine)}
    keys = [entry['key'] for entry in entries]
    keys = [*keys, *(key for key in stats.logged_totals(log) if key not in keys)]
    moved = [key for key in keys
             if not stats.same(stats.kind_of(was[key]['type']), now[key]['value'], was[key]['value'])]
    return [row(labels.get(key, key), was[key]['value'], now[key]['value']) for key in moved]


def describe(before, after, plan, log, engine, language):
    """The preview rows for a plan core.apply has already applied and verified: before and after are its bytes."""
    plan = core.validate_plan(plan, engine)
    rows = world_rows(log)
    if plan.get('money'):
        rows = [*rows, *money_rows(before, after, plan['money'], engine, language)]
    if outfits.has_edits(plan.get('outfits')):
        rows = [*rows, *outfit_rows(before, after, plan['outfits'], engine, language)]
    if plan.get('completion', {}).get('parts'):
        rows = [*rows, row(translate(language, 'change_completion'), completion.figure(before, engine),
                           completion.figure(after, engine))]
    if 'cheats' in plan:
        rows = [*rows, *cheat_rows(before, after, plan, engine, language)]
    if plan.get('stats'):
        rows = [*rows, *stat_rows(before, after, plan['stats'], log, engine)]
    return rows
