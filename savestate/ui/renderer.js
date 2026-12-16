'use strict';

const $ = id => document.getElementById(id);
const api = window.savestate;
const profileForm = $('profileForm');
const settingsForm = $('settingsForm');
let state;
let draft;
let editor = {};
let fields = [];

function element(tag, text, css) {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  if (css) node.className = css;
  return node;
}

function alertUser(message, error = false) {
  $('notice').hidden = !message;
  $('notice').textContent = message;
  $('notice').classList.toggle('error', error);
}

async function task(button, action) {
  if (button) button.disabled = true;
  alertUser('');
  try {
    await action();
  } catch (error) {
    alertUser(String(error.message).replace(/^Error invoking remote method '[^']+': Error: /, ''), true);
  } finally {
    if (button) button.disabled = false;
  }
}

function bind(id, action) {
  const button = $(id);
  button.addEventListener('click', () => void task(button, action));
}

function actionButton(label, action) {
  const button = element('button', label);
  button.type = 'button';
  button.addEventListener('click', () => void task(button, action));
  return button;
}

function selectPage(id) {
  for (const button of document.querySelectorAll('[data-page]')) {
    const selected = button.dataset.page === id;
    $(button.dataset.page).hidden = !selected;
    if (selected) button.setAttribute('aria-current', 'page');
    else button.removeAttribute('aria-current');
  }
  alertUser('');
}
document.querySelectorAll('[data-page]').forEach(button => button.addEventListener('click', () => selectPage(button.dataset.page)));

function empty(text) {
  return element('p', text, 'card');
}

function renderProfiles() {
  const list = $('profileList');
  list.replaceChildren();
  if (!state.profiles.length) list.append(empty('Add a profile for a save file or a folder that contains your saves.'));
  for (const profile of state.profiles) {
    const card = element('article', undefined, 'card');
    const row = element('div', undefined, 'row');
    const info = element('div');
    const details = [profile.runtime, profile.enabled ? 'Every ' + profile.minutes + ' min' : 'Manual only'].filter(Boolean);
    info.append(element('h2', profile.name), element('small', details.join(' · ')), element('p', profile.source));
    const status = state.activity[profile.id];
    if (status) info.append(element('small', new Date(status.time).toLocaleTimeString() + ' · ' + status.text));
    const buttons = element('div', undefined, 'actions');
    if (profile.launcher) buttons.append(actionButton('Play', () => api.call('launch', { id: profile.id })));
    buttons.append(actionButton('Snapshot now', async () => {
      await api.call('capture', { id: profile.id });
      await refresh();
      alertUser('Snapshot saved.');
    }));
    buttons.append(actionButton('Edit profile', () => editProfile(profile)));
    if (profile.target !== 'local') {
      buttons.append(actionButton('Console help', () => api.call('help', { target: profile.target })));
    }
    row.append(info, buttons);
    card.append(row);
    list.append(card);
  }
}

function renderLibrary() {
  if (!state) return;
  const list = $('snapshots');
  list.replaceChildren();
  const query = $('search').value.trim().toLowerCase();
  const entries = state.items.filter(entry => (entry.label + ' ' + entry.type).toLowerCase().includes(query));
  if (!entries.length) list.append(empty(query ? 'No matching snapshots.' : 'Saved snapshots and imports will appear here.'));
  for (const entry of entries) {
    const card = element('article', undefined, 'card row');
    const info = element('div');
    info.append(element('h2', entry.label), element('small', [
      new Date(entry.created).toLocaleString(), entry.type, entry.count + (entry.count === 1 ? ' file' : ' files')
    ].join(' · ')));
    card.append(info, actionButton('Export copy', async () => {
      const result = await api.call('exportSave', { id: entry.id });
      if (result) alertUser('Exported to ' + result);
    }));
    list.append(card);
  }
}

async function refresh() {
  const first = !state;
  state = await api.call('state');
  $('version').textContent = 'Version ' + state.version;
  if (first) {
    settingsForm.elements.autoUpdate.checked = state.autoUpdate;
    settingsForm.elements.openNotes.checked = state.openNotes;
  }
  $('updateStatus').textContent = state.updateStatus;
  $('downloadUpdate').hidden = state.updateStatus !== 'An update is available.';
  $('installUpdate').hidden = !state.installReady;
  renderProfiles();
  renderLibrary();
}

function editProfile(profile = {}) {
  draft = { id: profile.id };
  profileForm.reset();
  profileForm.querySelector('#removeProfile')?.remove();
  $('profileHeading').textContent = profile.id ? 'Edit profile' : 'New profile';
  $('sourcePath').textContent = profile.source || 'Choose a file or dedicated saves folder';
  $('outboxPath').textContent = profile.outbox || 'Library only';
  $('launcherPath').textContent = profile.launcher || 'No launcher selected';
  for (const name of ['name', 'runtime', 'minutes', 'retain', 'target']) {
    if (profile[name] !== undefined) profileForm.elements[name].value = profile[name];
  }
  profileForm.elements.enabled.checked = profile.enabled === true;
  $('handoff').hidden = profileForm.elements.target.value === 'local';
  if (profile.id) {
    const remove = actionButton('Remove profile', async () => {
      if (!window.confirm('Remove this profile? Its saved snapshots will stay in the library.')) return;
      await api.call('removeProfile', { id: profile.id });
      profileForm.hidden = true;
      await refresh();
    });
    remove.id = 'removeProfile';
    $('cancelProfile').after(remove);
  }
  profileForm.hidden = false;
  profileForm.elements.name.focus();
}

bind('addProfile', () => editProfile());
bind('cancelProfile', () => { profileForm.hidden = true; });
profileForm.elements.target.addEventListener('change', () => { $('handoff').hidden = profileForm.elements.target.value === 'local'; });

for (const [id, type] of [['pickFile', 'file'], ['pickFolder', 'folder'], ['pickOutbox', 'outbox'], ['pickLauncher', 'launcher']]) {
  bind(id, async () => {
    const selected = await api.call('pick', { type });
    if (!selected) return;
    if (type === 'file' || type === 'folder') {
      draft.sourceToken = selected.token;
      draft.sourceType = type;
      $('sourcePath').textContent = selected.path;
    } else {
      draft[type + 'Token'] = selected.token;
      draft[type === 'outbox' ? 'clearOutbox' : 'clearLauncher'] = false;
      $(type + 'Path').textContent = selected.path;
    }
  });
}
bind('clearOutbox', () => { draft.clearOutbox = true; $('outboxPath').textContent = 'Library only'; });
bind('clearLauncher', () => { draft.clearLauncher = true; $('launcherPath').textContent = 'No launcher selected'; });

profileForm.addEventListener('submit', event => {
  event.preventDefault();
  void task(event.submitter, async () => {
    await api.call('saveProfile', { ...draft, ...Object.fromEntries(new FormData(profileForm)), enabled: profileForm.elements.enabled.checked });
    profileForm.hidden = true;
    await refresh();
    alertUser('Profile saved.');
  });
});

$('search').addEventListener('input', renderLibrary);
for (const [id, type] of [['importFile', 'file'], ['importFolder', 'folder']]) {
  bind(id, async () => {
    const entry = await api.call('importSave', { type });
    if (entry) {
      await refresh();
      alertUser('Added to the library.');
    }
  });
}

for (const [id, type] of [['openSave', 'editor'], ['openLarp', 'larpSlot']]) {
  bind(id, async () => {
    const file = await api.call('pick', { type });
    if (!file) return;
    const larp = type === 'larpSlot';
    editor = { keyToken: editor.keyToken, token: file.token, larp };
    $('editorSource').textContent = file.path;
    $('slot').replaceChildren();
    $('slotLabel').hidden = true;
    $('editFields').hidden = true;
    $('editPreview').hidden = true;
    $('loadFields').hidden = true;
    if (!larp) {
      const result = await api.call('scanEditor', editor);
      const supported = result.saves.filter(save => save.supported);
      for (const save of supported) {
        const option = element('option', save.title || save.name || save.slot || 'Save slot');
        option.value = save.id;
        $('slot').append(option);
      }
      $('slotLabel').hidden = supported.length < 2;
      if (!supported.length && result.format !== 'jsav') throw Error('This file has no recognized story save slots.');
      if (result.format === 'jsav') $('slot').replaceChildren();
    }
    $('loadFields').hidden = false;
  });
}
bind('openKeys', async () => {
  const file = await api.call('pick', { type: 'keys' });
  if (!file) return;
  editor.keyToken = file.token;
  $('formatFile').textContent = 'Format file: ' + file.path;
  $('formatFile').hidden = false;
});
bind('loadFields', async () => {
  const value = $('slot').value;
  const result = await api.call('inspectEditor', { ...editor, slot: value === '' ? null : Number(value) });
  editor.session = result.session;
  buildFields(result.report);
  $('editFields').hidden = false;
  $('editPreview').hidden = true;
});

function group(title, open, add) {
  const body = element('details');
  body.open = open;
  body.append(element('summary', title));
  add(body);
  if (body.children.length > 1) $('editOptions').append(body);
}

function field(parent, label, options, apply) {
  const wrapper = element('label', label, options.type === 'checkbox' ? 'check' : '');
  const input = element('input');
  for (const [key, value] of Object.entries(options)) input[key] = value;
  wrapper.append(input);
  parent.append(wrapper);
  fields.push(plan => {
    if (input.type === 'checkbox' ? input.checked : input.value !== '' && input.value !== input.defaultValue) {
      apply(plan, input.type === 'number' ? input.valueAsNumber : input.type === 'checkbox' ? true : input.value);
    }
  });
}

function buildFields(report) {
  $('editOptions').replaceChildren();
  fields = [];
  group('Balances', true, body => {
    for (const row of report.money?.items || []) {
      const label = row.kind === 'cash' ? row.owner + ' cash' : row.kind === 'savings' ? 'Family savings' : 'Bank account';
      field(body, label, { type: 'number', min: 0, max: row.max, defaultValue: row.value },
        (plan, value) => (plan.money ??= []).push({ id: row.id, value }));
    }
  });
  group('Characters', true, body => {
    if (report.world && report.world.available !== false) {
      field(body, 'Set health', { type: 'number', min: 1, max: report.limits.healthMax },
        (plan, value) => { (plan.character ??= {}).health = value; });
      field(body, 'Fill armour', { type: 'checkbox' }, plan => { (plan.character ??= {}).fullArmour = true; });
    }
    if (report.capacities && report.capacities.available !== false) field(body, 'Max character attributes', { type: 'checkbox' }, plan => {
      (plan.character ??= {}).maxAttributes = true;
    });
  });
  group('Saved outfits', false, body => {
    for (const character of report.outfits?.characters || []) {
      for (const outfit of character.outfits.filter(item => item.state === 'add')) {
        field(body, character.name + ' · ' + outfit.name, { type: 'checkbox' }, plan => {
          const outfits = plan.outfits ??= {};
          const who = outfits[character.key] ??= { add: [] };
          who.add.push(outfit.id);
        });
      }
    }
  });
  group('Story completion', false, body => {
    for (const part of report.completion?.parts || []) {
      if (part.available) field(body, part.key + ' · ' + part.risk, { type: 'checkbox' }, plan => {
        (plan.completion ??= { parts: [] }).parts.push(part.key);
      });
    }
  });
  group('Garage', false, body => {
    for (const row of report.garage || []) {
      field(body, row.label || row.model || 'License plate', { type: 'text', maxLength: 8, defaultValue: row.plate || '' },
        (plan, value) => (plan.garage ??= { plates: [] }).plates.push({ key: row.key, from: row.plate, to: value }));
    }
  });
  if (!fields.length) $('editOptions').append(element('p', 'This save has no editable fields in Savestate.'));
}

$('editFields').addEventListener('input', () => { $('editPreview').hidden = true; });
$('editFields').addEventListener('submit', event => {
  event.preventDefault();
  void task(event.submitter, async () => {
    const plan = {};
    for (const read of fields) read(plan);
    if (!Object.keys(plan).length) throw Error('Choose a value or checklist item to edit.');
    const result = await api.call('previewEditor', { session: editor.session, plan });
    if (!result.changes.length) throw Error('The selected edits did not change this save.');
    $('changeList').replaceChildren(...result.changes.map(change => {
      const value = value => typeof value === 'object' ? JSON.stringify(value) : String(value ?? '');
      return element('li', (change.label || change.name || 'Field') + ' · ' + value(change.from ?? change.before) + ' → ' + value(change.to ?? change.after));
    }));
    $('editPreview').hidden = false;
  });
});
bind('writeSave', async () => {
  const destination = await api.call('writeEditor');
  if (destination) {
    $('editPreview').hidden = true;
    alertUser('Exported edited copy to ' + destination);
  }
});

settingsForm.addEventListener('submit', event => {
  event.preventDefault();
  void task(event.submitter, async () => {
    const { autoUpdate, openNotes } = settingsForm.elements;
    await api.call('settings', { autoUpdate: autoUpdate.checked, openNotes: openNotes.checked });
    alertUser('Settings saved.');
  });
});
bind('checkUpdate', () => api.call('check'));
bind('downloadUpdate', () => api.call('download'));
bind('installUpdate', () => api.call('install'));
bind('releaseNotes', () => api.call('help', { target: 'releases' }));
bind('dataFolder', () => api.call('dataFolder'));
api.onRefresh(() => void refresh().catch(error => alertUser(error.message, true)));
void task(null, refresh);
