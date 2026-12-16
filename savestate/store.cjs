const fs = require('node:fs/promises');
const { createReadStream, constants } = require('node:fs');
const path = require('node:path');
const { createHash, randomUUID } = require('node:crypto');

const idPattern = /^[a-f0-9-]{36}$/;
const defaults = { profiles: [], autoUpdate: true, openNotes: true, lastVersion: null, legacyImported: false };
const MAX_FILES = 10_000;
const MAX_BYTES = 4 * 1024 ** 3;

function within(parent, target) {
  const relative = path.relative(parent, target);
  return relative === '' || (!path.isAbsolute(relative) && relative !== '..' && !relative.startsWith('..' + path.sep));
}

async function writeJson(file, data) {
  const temporary = file + '.' + randomUUID() + '.tmp';
  try {
    await fs.writeFile(temporary, JSON.stringify(data, null, 2), { mode: 0o600, flag: 'wx' });
    await fs.rename(temporary, file);
  } finally {
    await fs.rm(temporary, { force: true });
  }
}

async function walk(root) {
  const files = [];
  let total = 0;
  async function visit(source, relative) {
    const info = await fs.lstat(source, { bigint: true });
    if (info.isSymbolicLink()) throw Error('Choose a save location without linked files or folders.');
    if (info.isDirectory()) {
      for (const entry of (await fs.readdir(source)).sort()) {
        await visit(path.join(source, entry), path.join(relative, entry));
      }
      return;
    }
    if (!info.isFile()) throw Error('The save location contains an unsupported file type.');
    total += Number(info.size);
    if (files.length >= MAX_FILES || total > MAX_BYTES) throw Error('Choose a smaller folder dedicated to saves (10,000 files or 4 GiB maximum).');
    files.push({ name: relative || path.basename(source), source, stamp: [info.size, info.mtimeNs, info.ctimeNs, info.ino].map(String).join(':') });
  }
  await visit(root, '');
  if (!files.length) throw Error('This folder has no files yet. Save in the game, then try again.');
  return files;
}

async function hashFile(file) {
  const hash = createHash('sha256');
  for await (const chunk of createReadStream(file)) hash.update(chunk);
  return hash.digest('hex');
}

async function manifest(files, target) {
  const items = [];
  for (const file of files) {
    let digest;
    if (target) {
      const copy = path.join(target, file.name);
      await fs.mkdir(path.dirname(copy), { recursive: true });
      await fs.copyFile(file.source, copy, constants.COPYFILE_EXCL);
      digest = await hashFile(copy);
      if (digest !== await hashFile(file.source)) throw Error('The game is writing this save. Try again shortly.');
    } else {
      digest = await hashFile(file.source);
    }
    items.push([file.name.split(path.sep).join('/'), digest]);
  }
  return createHash('sha256').update(JSON.stringify(items)).digest('hex');
}

class Store {
  constructor(root) {
    this.root = root;
    this.library = path.join(root, 'library');
    this.settingsFile = path.join(root, 'settings.json');
  }

  async load() {
    await fs.mkdir(this.library, { recursive: true, mode: 0o700 });
    try {
      const current = JSON.parse(await fs.readFile(this.settingsFile, 'utf8'));
      if (!Array.isArray(current.profiles)) throw Error('Invalid Savestate settings.');
      this.settings = { ...defaults, ...current };
    } catch (error) {
      if (error.code !== 'ENOENT') throw error;
      this.settings = structuredClone(defaults);
    }
    return this.settings;
  }

  async save(changes) {
    const next = { ...this.settings, ...changes };
    await writeJson(this.settingsFile, next);
    this.settings = next;
  }

  async entries() {
    const entries = [];
    for (const entry of await fs.readdir(this.library, { withFileTypes: true })) {
      if (!entry.isDirectory() || !idPattern.test(entry.name)) continue;
      try {
        const record = JSON.parse(await fs.readFile(path.join(this.library, entry.name, 'snapshot.json'), 'utf8'));
        if (record.id === entry.name) entries.push(record);
      } catch (error) {
        if (error.code !== 'ENOENT' && !(error instanceof SyntaxError)) throw error;
      }
    }
    return entries.sort((a, b) => b.created.localeCompare(a.created));
  }

  async snapshot(profile, type, label = profile.name) {
    const source = await fs.realpath(profile.source);
    const root = await fs.realpath(this.root);
    if (within(source, root) || within(root, source)) throw Error('Choose a save location outside Savestate’s data folder.');
    if (!(await fs.lstat(profile.source)).isSymbolicLink()) {
      const id = randomUUID();
      const staging = await fs.mkdtemp(path.join(this.library, '.capture-'));
      try {
        const target = path.join(staging, 'files');
        await fs.mkdir(target);
        const before = await walk(source);
        const digest = await manifest(before, target);
        const after = await walk(source);
        const inventory = files => files.map(file => [file.name, file.stamp]);
        if (JSON.stringify(inventory(before)) !== JSON.stringify(inventory(after))) {
          throw Error('The game is writing this save. Try again shortly.');
        }
        if (type === 'scheduled') {
          const previous = (await this.entries()).find(entry => entry.profileId === profile.id && entry.type !== 'imported');
          if (previous?.digest === digest) return { entry: previous, unchanged: true };
        }
        const entry = { id, profileId: profile.id, label, type, digest, count: before.length, created: new Date().toISOString() };
        await writeJson(path.join(staging, 'snapshot.json'), entry);
        await fs.rename(staging, path.join(this.library, id));
        return { entry, unchanged: false };
      } finally {
        await fs.rm(staging, { recursive: true, force: true });
      }
    }
    throw Error('Choose the original file or folder instead of a shortcut.');
  }

  async prune(profile) {
    const scheduled = (await this.entries()).filter(entry => entry.profileId === profile.id && entry.type === 'scheduled');
    for (const entry of scheduled.slice(profile.retain)) {
      await fs.rm(path.join(this.library, entry.id), { recursive: true, force: true });
    }
  }

  async export(id, folder) {
    if (!idPattern.test(id)) throw Error('Unknown snapshot.');
    const entry = (await this.entries()).find(item => item.id === id);
    if (!entry) throw Error('This snapshot is no longer in the library.');
    const destination = await fs.realpath(folder);
    if (within(await fs.realpath(this.root), destination)) throw Error('Choose a folder outside Savestate’s data folder.');
    const output = path.join(destination, 'Savestate-' + entry.id);
    try {
      const existing = await walk(output);
      if (await manifest(existing) === entry.digest) return output;
      throw Error('An export already exists at this location with different contents. Choose another folder.');
    } catch (error) {
      if (error.code !== 'ENOENT') throw error;
    }
    const staging = await fs.mkdtemp(path.join(destination, '.savestate-'));
    try {
      const files = await walk(path.join(this.library, id, 'files'));
      if (await manifest(files, staging) !== entry.digest) throw Error('The saved snapshot failed its integrity check.');
      await fs.rename(staging, output);
      return output;
    } finally {
      await fs.rm(staging, { recursive: true, force: true });
    }
  }
}

module.exports = { Store, idPattern, within };
