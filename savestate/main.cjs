const { app, BrowserWindow, ipcMain, dialog, shell, Menu } = require('electron');
const fs = require('node:fs/promises');
const path = require('node:path');
const { randomUUID } = require('node:crypto');
const { spawn } = require('node:child_process');
const { Store, within } = require('./store.cjs');
const { autoUpdater } = require('electron-updater');

const releaseSite = 'https://github.com/the-decrypter/gta6-saveswap/releases';
const support = {
  xbox: 'https://support.xbox.com/en-US/help/games-apps/game-setup-and-play/cloud-game-saves-faq',
  ps5: 'https://www.playstation.com/en-us/support/hardware/transfer-games-saved-data-ps4-ps5/'
};
const version = app.getVersion();
const beta = version.includes('-');
const store = new Store(path.join(app.getPath('appData'), 'Runtime Control Savestate Data'));
let window;
let timer;
let updateStatus = 'Ready to check for updates.';
let installReady = false;
let operations = Promise.resolve();
const lastCheck = new Map();
const activity = new Map();
const selections = new Map();
let preview;

function serialized(task) {
  const next = operations.then(task);
  operations = next.catch(() => {});
  return next;
}

function publishState() {
  if (window && !window.isDestroyed()) window.webContents.send('refresh');
}

async function choose(kind, title) {
  const result = await dialog.showOpenDialog(window, { title, properties: [kind === 'folder' ? 'openDirectory' : 'openFile'] });
  return result.canceled ? null : result.filePaths[0];
}

function grant(type, file) {
  const token = randomUUID();
  if (selections.size >= 100) selections.delete(selections.keys().next().value);
  selections.set(token, { type, file });
  return { token, path: file };
}

function selected(token, type) {
  const entry = selections.get(token);
  if (!entry || entry.type !== type) throw Error('Choose this file or folder again.');
  return entry.file;
}

function profileById(id) {
  const profile = store.settings.profiles.find(item => item.id === id);
  if (!profile) throw Error('This profile no longer exists.');
  return profile;
}

async function capture(profile, type) {
  const result = await store.snapshot(profile, type);
  if (profile.outbox) await store.export(result.entry.id, profile.outbox);
  if (type === 'scheduled') await store.prune(profile);
  activity.set(profile.id, {
    time: new Date().toISOString(),
    text: result.unchanged ? 'No changes since the last snapshot.' : profile.outbox ? 'Snapshot saved and exported.' : 'Snapshot saved.'
  });
  return result.entry;
}

async function tick() {
  const now = Date.now();
  for (const profile of store.settings.profiles) {
    if (!profile.enabled || now - (lastCheck.get(profile.id) ?? now) < profile.minutes * 60_000) continue;
    lastCheck.set(profile.id, now);
    try {
      await capture(profile, 'scheduled');
    } catch (error) {
      activity.set(profile.id, { time: new Date().toISOString(), text: error.message });
    }
    publishState();
  }
}

async function migrateLegacy() {
  if (process.platform !== 'win32' || !process.env.LOCALAPPDATA || store.settings.legacyImported) return;
  const root = path.join(process.env.LOCALAPPDATA, 'LarpSaveStudio');
  const files = await Promise.all(['larp-folder.txt', 'installations.txt'].map(async file => {
    try {
      return (await fs.readFile(path.join(root, file), 'utf8')).replace(/^\uFEFF/, '').split(/\r?\n/);
    } catch (error) {
      if (error.code !== 'ENOENT') throw error;
      return [];
    }
  }));
  const profiles = [...store.settings.profiles];
  for (const install of new Set(files.flat().map(line => line.trim()).filter(item => path.isAbsolute(item)))) {
    const source = path.join(install, 'data', '7952987A', 'saves');
    if (profiles.some(item => item.source.toLowerCase() === source.toLowerCase())) continue;
    try {
      if ((await fs.lstat(source)).isDirectory()) {
        profiles.push({ id: randomUUID(), name: 'LarpCity · ' + path.basename(install), source, runtime: 'LarpCity',
          enabled: false, minutes: 10, retain: 20, outbox: null, target: 'local', launcher: null });
      }
    } catch (error) {
      if (error.code !== 'ENOENT') throw error;
    }
  }
  await store.save({ profiles, legacyImported: true });
}

function bridge(request) {
  const root = app.isPackaged ? path.join(process.resourcesPath, 'engine') : path.join(__dirname, 'build', 'engine');
  const executable = path.join(root, 'helper', process.platform === 'win32' ? 'savestate-engine.exe' : 'savestate-engine');
  return new Promise((resolve, reject) => {
    const child = spawn(executable, [path.join(root, 'source')], { cwd: root, windowsHide: true, stdio: ['pipe', 'pipe', 'ignore'] });
    const timeout = setTimeout(() => {
      child.kill();
      reject(Error('The save editor timed out.'));
    }, 90_000);
    let output = '';
    child.stdout.setEncoding('utf8');
    child.stdout.on('data', chunk => {
      output += chunk;
      if (output.length > 8 * 1024 ** 2) {
        child.kill();
        reject(Error('The save editor returned too much data.'));
      }
    });
    child.on('error', () => {
      clearTimeout(timeout);
      reject(Error('The save editor engine is missing. Use a packaged build or build the engine first.'));
    });
    child.stdin.on('error', () => {});
    child.on('close', code => {
      clearTimeout(timeout);
      try {
        if (code !== 0) throw Error('The save editor could not open this save.');
        const reply = JSON.parse(output);
        if (reply.error) throw Error(reply.error);
        resolve(reply.result);
      } catch (error) {
        reject(error);
      }
    });
    child.stdin.end(JSON.stringify(request) + '\n');
  });
}

async function checkUpdate() {
  if (!app.isPackaged || (process.platform === 'linux' && !process.env.APPIMAGE)) {
    updateStatus = 'Automatic updates are available in installed builds and AppImages.';
    publishState();
    return;
  }
  await autoUpdater.checkForUpdates().catch(() => {});
}

function setupUpdates() {
  autoUpdater.allowPrerelease = beta;
  autoUpdater.allowDowngrade = false;
  autoUpdater.autoDownload = false;
  autoUpdater.autoInstallOnAppQuit = store.settings.autoUpdate;
  for (const [event, message] of Object.entries({
    'checking-for-update': 'Checking GitHub for updates…',
    'update-not-available': 'You’re using the latest available version.',
    'download-progress': 'Downloading update…',
    error: 'Update failed. Try again or open GitHub Releases.'
  })) {
    autoUpdater.on(event, () => { updateStatus = message; publishState(); });
  }
  autoUpdater.on('update-available', () => {
    updateStatus = 'An update is available.';
    publishState();
    if (store.settings.autoUpdate) void autoUpdater.downloadUpdate().catch(() => {});
  });
  autoUpdater.on('update-downloaded', () => {
    updateStatus = 'Update downloaded. Restart to install.';
    installReady = true;
    publishState();
  });
  if (store.settings.autoUpdate) {
    void checkUpdate();
  }
  timer = setInterval(() => {
    if (store.settings.autoUpdate && !installReady) void checkUpdate();
  }, 3600_000);
}

async function createWindow() {
  window = new BrowserWindow({
    width: 1200, height: 850, minWidth: 780, minHeight: 600, show: false, backgroundColor: '#10151c',
    webPreferences: { preload: path.join(__dirname, 'preload.cjs'), contextIsolation: true, sandbox: true, nodeIntegration: false }
  });
  window.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
  window.webContents.on('will-navigate', event => event.preventDefault());
  await window.loadFile(path.join(__dirname, 'ui', 'index.html'));
  window.show();
}

const handlers = {
  state: async () => ({ version, ...store.settings, items: await store.entries(), activity: Object.fromEntries(activity), updateStatus, installReady }),
  pick: async ({ type }) => {
    const options = {
      folder: ['folder', 'Choose the folder that contains your game saves'],
      file: ['file', 'Choose a game save'],
      outbox: ['folder', 'Choose an export folder'],
      editor: ['file', 'Choose a decrypted save, ASAV file, or Save Garage archive'],
      larpSlot: ['folder', 'Choose a LarpCity slot revision folder containing 0, 1, and manifest'],
      keys: ['file', 'Choose your local Save Garage format file'],
      launcher: ['file', 'Choose an executable you trust']
    };
    if (!Object.hasOwn(options, type)) throw Error('Unknown file picker.');
    const file = await choose(...options[type]);
    return file ? grant(type, file) : null;
  },
  saveProfile: async (data) => {
    const old = data.id ? profileById(data.id) : null;
    const source = data.sourceToken ? selected(data.sourceToken, data.sourceType === 'file' ? 'file' : 'folder') : old?.source;
    const name = String(data.name ?? '').trim().slice(0, 80);
    const runtime = String(data.runtime ?? '').trim().slice(0, 50);
    const minutes = Number(data.minutes);
    const retain = Number(data.retain);
    if (!name || !source || !Number.isInteger(minutes) || minutes < 1 || minutes > 1440 ||
        !Number.isInteger(retain) || retain < 1 || retain > 200) {
      throw Error('Enter a profile name and save location, an interval from 1 to 1440 minutes, and retention from 1 to 200.');
    }
    const outbox = data.clearOutbox ? null : data.outboxToken ? selected(data.outboxToken, 'outbox') : old?.outbox ?? null;
    if (outbox && (within(await fs.realpath(source), await fs.realpath(outbox)) ||
        within(await fs.realpath(store.root), await fs.realpath(outbox)))) {
      throw Error('Select an export folder outside the source and app data folders.');
    }
    const launcher = data.clearLauncher ? null : data.launcherToken ? selected(data.launcherToken, 'launcher') : old?.launcher ?? null;
    const profile = { id: old?.id ?? randomUUID(), name, runtime, source, minutes, retain, enabled: data.enabled === true, outbox,
      target: ['local', 'xbox', 'ps5'].includes(data.target) ? data.target : 'local', launcher };
    await store.save({ profiles: [...store.settings.profiles.filter(item => item.id !== profile.id), profile] });
    lastCheck.set(profile.id, Date.now());
    activity.delete(profile.id);
  },
  removeProfile: async ({ id }) => {
    profileById(id);
    await store.save({ profiles: store.settings.profiles.filter(item => item.id !== id) });
    lastCheck.delete(id);
    activity.delete(id);
  },
  capture: ({ id }) => capture(profileById(id), 'manual'),
  importSave: async ({ type }) => {
    const file = await choose(type === 'folder' ? 'folder' : 'file', 'Choose a save or a console export you already have');
    if (!file) return null;
    return (await store.snapshot({ id: null, name: path.basename(file), source: file }, 'imported')).entry;
  },
  exportSave: async ({ id }) => {
    const folder = await choose('folder', 'Choose a destination for the verified save copy');
    return folder ? store.export(id, folder) : null;
  },
  launch: async ({ id }) => {
    const { launcher } = profileById(id);
    if (!launcher) throw Error('Choose a launcher in the profile first.');
    const response = await shell.openPath(launcher);
    if (response) throw Error(response);
  },
  settings: async ({ autoUpdate, openNotes }) => {
    await store.save({ autoUpdate: autoUpdate === true, openNotes: openNotes === true });
    autoUpdater.autoInstallOnAppQuit = store.settings.autoUpdate;
  },
  dataFolder: async () => shell.openPath(store.root),
  help: async ({ target }) => shell.openExternal(Object.hasOwn(support, target) ? support[target] : releaseSite),
  check: checkUpdate,
  download: () => { void autoUpdater.downloadUpdate().catch(() => {}); },
  install: () => { if (installReady) autoUpdater.quitAndInstall(true, true); },
  scanEditor: async ({ token, larp }) => larp ? null : bridge({ method: 'scan', source: selected(token, 'editor') }),
  inspectEditor: async ({ token, larp, slot, keyToken }) => {
    const request = { larp: larp === true, source: selected(token, larp ? 'larpSlot' : 'editor'), slot,
      keys: keyToken ? selected(keyToken, 'keys') : '' };
    preview = null;
    const result = await bridge({ ...request, method: 'inspect' });
    return { ...result, session: grant('editorSession', { ...request, fingerprint: result.fingerprint }).token };
  },
  previewEditor: async ({ session, plan }) => {
    const request = selected(session, 'editorSession');
    const result = await bridge({ ...request, plan, method: 'preview' });
    preview = { request, plan };
    return result;
  },
  writeEditor: async () => {
    if (!preview) throw Error('Preview the requested changes first.');
    const { request, plan } = preview;
    const folder = await choose('folder', 'Choose where to export the edited copy');
    if (!folder) return null;
    if (within(await fs.realpath(store.root), await fs.realpath(folder))) throw Error('Choose a folder outside Savestate’s data folder.');
    const output = path.join(folder, 'Savestate-edited-' + randomUUID() + (request.larp ? '' : '.jsav'));
    try {
      await bridge({ ...request, method: 'write', plan, output });
      preview = null;
      return output;
    } catch (error) {
      await fs.rm(output, { recursive: true, force: true });
      throw error;
    }
  }
};

if (!app.requestSingleInstanceLock()) {
  app.quit();
} else {
  app.on('second-instance', () => {
    if (!window || window.isDestroyed()) return;
    if (window.isMinimized()) window.restore();
    window.focus();
  });
  app.whenReady().then(async () => {
    await store.load();
    await migrateLegacy();
    for (const profile of store.settings.profiles) lastCheck.set(profile.id, Date.now());
    Menu.setApplicationMenu(null);
    ipcMain.handle('savestate', (event, action, data) => {
      if (event.sender !== window?.webContents || event.senderFrame !== event.sender.mainFrame ||
          !Object.hasOwn(handlers, action)) throw Error('Invalid request.');
      return serialized(() => handlers[action](data ?? {}));
    });
    await createWindow();
    setupUpdates();
    const current = store.settings.lastVersion;
    if (current !== version) {
      await serialized(async () => {
        if (current && store.settings.openNotes && app.isPackaged) await shell.openExternal(releaseSite + '/tag/v' + version).catch(() => {});
        await store.save({ lastVersion: version });
      });
    }
    setInterval(() => { void serialized(tick).catch(() => {}); }, 15_000).unref();
  }).catch(error => {
    dialog.showErrorBox('Savestate could not start', error.message);
    app.quit();
  });
  app.on('window-all-closed', () => app.quit());
  app.on('before-quit', () => clearInterval(timer));
}
