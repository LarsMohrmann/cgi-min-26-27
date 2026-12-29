// Saves stories. In claude.ai they live in the database of the page, otherwise in the browser (localStorage).
//
// Documents:  stories/<id>              title, premise, tone, player, keys, order of people and events
//             stories/<id>/people/<id>  one person with all conversations
//             stories/<id>/events/<id>  one event
const Store = (() => {
  // The same few functions as the claude.ai database, but in localStorage.
  function localDb() {
    const NAME = 'story-editor-db', listeners = [];
    let data = {};
    try { data = JSON.parse(localStorage.getItem(NAME)) || {}; } catch {}
    const snap = path => ({ id: path.split('/').pop(), exists: path in data, data: () => data[path], metadata: { fromCache: false } });
    const inside = (path, col) => path.startsWith(col + '/') && !path.slice(col.length + 1).includes('/');
    const changed = path => {
      localStorage.setItem(NAME, JSON.stringify(data));
      listeners.filter(l => inside(path, l.col)).forEach(l => l.send());
    };
    return {
      doc: path => ({
        set: async v => { data[path] = JSON.parse(JSON.stringify(v)); changed(path); },
        delete: async () => { delete data[path]; changed(path); },
      }),
      collection: col => {
        const all = () => ({ docs: Object.keys(data).filter(p => inside(p, col)).map(snap), metadata: { fromCache: false } });
        return {
          get: async () => all(),
          onSnapshot: next => {
            const l = { col, send: () => next(all()) };
            listeners.push(l);
            setTimeout(l.send);
            return () => listeners.splice(listeners.indexOf(l), 1);
          },
        };
      },
    };
  }

  // JSON with sorted keys, so that equal documents always give equal text.
  const canon = v => JSON.stringify(v, (k, x) => x && typeof x === 'object' && !Array.isArray(x)
    ? Object.fromEntries(Object.keys(x).sort().map(n => [n, x[n]])) : x);
  const copy = v => JSON.parse(JSON.stringify(v));

  let db, onStatus = () => {}, onChange = () => {};
  let stories = [];          // [{ id, title }]
  let id = null, story = null;
  let saved = {};            // path -> canonical text of what the database holds
  let busy = new Set();      // paths that are being written
  let ready = {};            // which parts of the open story have arrived
  let parts = {};
  let stops = [], timer = 0, saving = false;

  const metaOf = s => ({ title: s.title, premise: s.premise, tone: s.tone, player: s.player, keys: s.keys,
    peopleOrder: s.people.map(p => p.id), eventsOrder: s.events.map(e => e.id) });

  function documents() {
    const root = 'stories/' + id, docs = { [root]: metaOf(story) };
    story.people.forEach(p => { docs[root + '/people/' + p.id] = p; });
    story.events.forEach(e => { docs[root + '/events/' + e.id] = e; });
    return docs;
  }

  function sorted(items, order) {
    const pos = i => { const n = (order || []).indexOf(i.id); return n < 0 ? 1e6 : n; };
    return [...items].sort((a, b) => pos(a) - pos(b));
  }

  function build() {
    const root = 'stories/' + id, meta = parts.meta || {};
    story = Story.cleanStory({
      ...meta, people: sorted(Object.values(parts.people), meta.peopleOrder), events: sorted(Object.values(parts.events), meta.eventsOrder),
    });
    saved = { [root]: canon(parts.meta) };
    for (const kind of ['people', 'events']) for (const [k, v] of Object.entries(parts[kind])) saved[root + '/' + kind + '/' + k] = canon(v);
    // Cleaning can add missing fields. That is not a change by the author, so it is not written back by itself.
    const docs = documents();
    for (const p of Object.keys(docs)) if (p in saved) saved[p] = canon(docs[p]);
  }

  // Takes over a change from the database (another tab, or Claude), but never over unsaved work.
  function merge(kind, docs) {
    const root = 'stories/' + id + '/' + kind + '/', mine = documents();
    const main = 'stories/' + id, untouched = canon(mine[main]) === saved[main];
    let news = false;
    const incoming = new Set();
    for (const d of docs) {
      const path = root + d.id;
      incoming.add(path);
      if (busy.has(path)) continue;
      const item = kind === 'people' ? Story.cleanPerson(copy(d.data())) : Story.cleanEvent(copy(d.data()));
      item.id = d.id;
      const text = canon(item);
      if (text === saved[path]) continue;
      if (path in saved ? (path in mine ? canon(mine[path]) !== saved[path] : true) : path in mine) continue;
      const at = story[kind].findIndex(x => x.id === d.id);
      if (at < 0) story[kind].push(item); else story[kind][at] = item;
      saved[path] = text;
      news = true;
    }
    for (const path of Object.keys(saved)) {
      if (!path.startsWith(root) || incoming.has(path) || busy.has(path)) continue;
      if (path in mine && canon(mine[path]) === saved[path]) {
        story[kind] = story[kind].filter(x => root + x.id !== path);
        delete saved[path];
        news = true;
      }
    }
    if (!news) return;
    Story.registerKeys(story);
    // New keys and people from outside are not a change by the author: the story document that belongs to them arrives by itself.
    if (untouched) saved[main] = canon(metaOf(story));
    onChange('remote');
  }

  function mergeMeta(meta) {
    const path = 'stories/' + id;
    if (busy.has(path) || !story || canon(metaOf(story)) !== saved[path]) return;
    const next = Story.cleanStory({ ...copy(meta), people: [], events: [] });
    const { title, premise, tone, player, keys } = next;
    const old = saved[path];
    Object.assign(story, { title, premise, tone, player, keys: { ...keys } });
    story.people = sorted(story.people, meta.peopleOrder);
    story.events = sorted(story.events, meta.eventsOrder);
    Story.registerKeys(story);
    saved[path] = canon(metaOf(story));
    if (saved[path] !== old) onChange('remote');
  }

  function open(newId) {
    stops.forEach(s => s());
    stops = [];
    clearTimeout(timer);
    id = newId; story = null; saved = {}; busy = new Set(); ready = {}; parts = {};
    onChange('open');
    const root = 'stories/' + id;
    const slow = setTimeout(() => { if (!story) onStatus('error', 'Der Speicher antwortet gerade nicht.'); }, 10000);
    for (const kind of ['people', 'events']) {
      stops.push(db.collection(root + '/' + kind).onSnapshot(snap => {
        if (id !== newId || snap.metadata.fromCache) return;
        if (story) return merge(kind, snap.docs);
        parts[kind] = Object.fromEntries(snap.docs.map(d => [d.id, copy(d.data())]));
        ready[kind] = true;
        start();
      }, e => onStatus('error', 'Laden fehlgeschlagen: ' + e.message)));
    }
    function start() {
      parts.meta ||= stories.find(s => s.id === newId)?.data;
      if (!ready.people || !ready.events || !parts.meta || story) return;
      clearTimeout(slow);
      build();
      onStatus('saved');
      onChange('open');
    }
    open.start = start;
  }

  async function init(handlers) {
    ({ onStatus, onChange } = handlers);
    db = window.claude?.use ? await claude.use('db') : null;
    const local = !db;
    if (local) db = localDb();
    let first = true;
    const slow = setTimeout(() => onStatus('error', 'Der Speicher antwortet gerade nicht.'), 10000);
    db.collection('stories').onSnapshot(snap => {
      if (snap.metadata.fromCache) return;
      clearTimeout(slow);
      stories = snap.docs.map(d => ({ id: d.id, title: d.data().title, data: copy(d.data()) }));
      if (id && !story) open.start?.();
      else if (id) { const s = stories.find(s => s.id === id); if (s) mergeMeta(s.data); }
      onChange(first ? 'first' : 'list');
      first = false;
    }, e => { clearTimeout(slow); onStatus('error', 'Laden fehlgeschlagen: ' + e.message); });
    return { local };
  }

  function touch() {
    onStatus('dirty');
    clearTimeout(timer);
    timer = setTimeout(flush, 700);
  }

  // Writes only the documents that really changed, one after the other.
  async function flush() {
    clearTimeout(timer);
    if (saving || !story) return;
    saving = true;
    const now = id;
    try {
      for (let again = true; again && id === now;) {
        again = false;
        const docs = documents();
        for (const [path, value] of Object.entries(docs)) {
          const text = canon(value);
          if (text === saved[path]) continue;
          again = true;
          onStatus('saving');
          busy.add(path);
          try { await db.doc(path).set(JSON.parse(text)); if (id === now) saved[path] = text; } finally { busy.delete(path); }
        }
        for (const path of Object.keys(saved)) {
          if (path in docs || id !== now) continue;
          busy.add(path);
          try { await db.doc(path).delete(); delete saved[path]; } finally { busy.delete(path); }
        }
      }
      onStatus('saved');
    } catch (e) {
      onStatus('error', e.code === 'quota_exceeded' ? 'Der Speicher ist voll.' : 'Nicht gespeichert: ' + (e.message || e));
    }
    saving = false;
  }

  // Writes a complete story as a new one and returns its id.
  async function create(data) {
    const s = Story.cleanStory(data), newId = Story.slug(s.title).slice(0, 24) + '_' + Math.random().toString(36).slice(2, 7);
    const root = 'stories/' + newId;
    for (const p of s.people) await db.doc(root + '/people/' + p.id).set(copy(p));
    for (const e of s.events) await db.doc(root + '/events/' + e.id).set(copy(e));
    await db.doc(root).set(copy(metaOf(s)));
    return newId;
  }

  async function remove(oldId) {
    if (oldId === id) { stops.forEach(s => s()); stops = []; clearTimeout(timer); id = null; story = null; }
    const root = 'stories/' + oldId;
    for (const kind of ['people', 'events']) {
      const snap = await db.collection(root + '/' + kind).get();
      for (const d of snap.docs) await db.doc(root + '/' + kind + '/' + d.id).delete();
    }
    await db.doc(root).delete();
  }

  return {
    init, open, touch, flush, create, remove,
    get stories() { return stories; }, get id() { return id; },
    get story() { return story; }, set story(s) { story = s; },
  };
})();
