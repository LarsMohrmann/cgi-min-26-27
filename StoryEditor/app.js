// User interface: header, the views (Geschichte, Personen, Ereignisse, Spielen, Prüfen) and the dialogs.
const $ = id => document.getElementById(id);

// Creates an element. Text is always added as text, never as HTML.
function h(tag, props, ...kids) {
  const el = document.createElement(tag);
  for (const [k, v] of Object.entries(props || {})) {
    if (v === undefined || v === null || v === false) continue;
    if (k.startsWith('on')) el.addEventListener(k.slice(2), v);
    else if (k === 'class') el.className = v;
    else if (k === 'value' || k === 'checked') el[k] = v;
    else el.setAttribute(k, v === true ? '' : v);
  }
  el.append(...kids.flat(9).filter(k => k !== undefined && k !== null && k !== false && k !== ''));
  if (tag === 'select' && props?.value !== undefined) el.value = props.value;
  return el;
}

// ---------- state ----------

const ui = { tab: 'play', story: null, person: null, event: null, open: {}, drafts: {}, games: {}, sound: true, filter: '' };
try { Object.assign(ui, JSON.parse(localStorage.getItem('story-editor-ui'))); } catch {}
const saveUi = () => { try { localStorage.setItem('story-editor-ui', JSON.stringify(ui)); } catch {} };
const S = () => Store.story;

let undo = [], redo = [], status = ['saved', ''], local = false, booted = false;
let play = { undo: [], fresh: new Set(), base: null, report: null };
let renderLater = false;

const snapshot = () => JSON.stringify(S());
let typing = null;     // state before the current field was changed

// For changes to the structure: remembers the old state, changes, saves, draws again.
function change(action) {
  undo.push(snapshot());
  undo = undo.slice(-60);
  redo = [];
  action();
  Story.registerKeys(S());
  Store.touch();
  render();
}
// For typing: one undo step per field, no redraw.
function typed() {
  if (typing) { undo.push(typing); typing = null; redo = []; }
  Store.touch();
  header();
}
document.addEventListener('focusin', e => { typing = S() && e.target.closest('[data-edit]') ? snapshot() : null; });

function travel(from, to) {
  if (!from.length) return;
  to.push(snapshot());
  Store.story = JSON.parse(from.pop());
  typing = null;
  Store.touch();
  render();
}

// ---------- small building blocks ----------

let fieldCount = 0;
function field(label, obj, key, { area, rows = 3, list, placeholder, onchange } = {}) {
  const id = 'f' + fieldCount++;
  const input = h(area ? 'textarea' : 'input', {
    id, rows: area ? rows : undefined, list, placeholder, value: obj[key] || '', 'data-edit': true,
    oninput: e => { obj[key] = e.target.value; typed(); }, onchange,
  });
  return h('div', { class: 'field' }, h('label', { for: id }, label), input);
}
const check = (label, obj, key, title) => h('label', { class: 'check', title }, h('input', {
  type: 'checkbox', checked: obj[key], onchange: e => { const v = e.target.checked; change(() => { obj[key] = v; }); },
}), label);
const btn = (label, onclick, cls = '', more = {}) => h('button', { type: 'button', class: cls, onclick, ...more }, label);
const mini = (label, title, onclick, disabled) => h('button', { type: 'button', class: 'mini', title, 'aria-label': title, onclick, disabled }, label);

function move(list, i, by) {
  const to = i + by;
  if (to < 0 || to >= list.length) return;
  change(() => { list.splice(to, 0, list.splice(i, 1)[0]); });
}
const order = (list, i) => [mini('↑', 'Nach oben', () => move(list, i, -1), i === 0), mini('↓', 'Nach unten', () => move(list, i, 1), i === list.length - 1)];

function newId(base, used) {
  const id = Story.slug(base);
  let n = 2, result = id;
  while (used.includes(result)) result = id + '_' + n++;
  return result;
}

function avatar(p, size = '') {
  let hue = 0;
  for (const c of p.id) hue = (hue * 31 + c.charCodeAt(0) * 137) % 360;
  return h('span', { class: 'avatar ' + size, style: `--hue:${hue}`, 'aria-hidden': 'true' }, (p.name || '?').slice(0, 1).toUpperCase());
}

function speaker(who, person) {
  if (who === 'npc') return person?.name || 'Person';
  if (who === 'player') return S().player.name || 'Spieler';
  if (who === 'think') return (S().player.name || 'Spieler') + ' denkt';
  if (who === 'narrator') return 'Erzähler';
  return S().people.find(p => p.id === who)?.name || who;
}

// "talked:ole" -> "mit Ole gesprochen"
function keyLabel(k) {
  const [kind, rest = ''] = k.split(/:(.*)/);
  if (!Story.isAuto(k)) return k;
  const [pid, cid, tid] = rest.split('/');
  if (kind === 'done') return 'erlebt: ' + (S().events.find(e => e.id === rest)?.name || rest);
  const p = S().people.find(p => p.id === pid), c = p?.conversations.find(c => c.id === cid);
  if (kind === 'talked') return `mit ${p?.name || pid} gesprochen`;
  if (kind === 'asked') return `${p?.name || pid} gefragt: ${c?.topics.find(t => t.id === tid)?.label || tid}`;
  return `${p?.name || pid}: „${c?.title || cid}“ ${kind === 'had' ? 'beendet' : 'begonnen'}`;
}

// ---------- dialogs ----------

const dialog = $('dialog');
function showDialog(...kids) {
  dialog.replaceChildren(...kids.flat(9).filter(Boolean));
  if (!dialog.open) dialog.showModal();
}
dialog.addEventListener('close', () => { dialog.oncancel = null; if (renderLater) { renderLater = false; render(); } });

function askText(title, value = '', note = '') {
  return new Promise(resolve => {
    let result = null;
    const input = h('input', { id: 'askText', value, 'aria-label': title });
    showDialog(h('form', { onsubmit: e => { e.preventDefault(); result = input.value.trim(); dialog.close(); } },
      h('h2', {}, title), note && h('p', { class: 'hint' }, note), input,
      h('div', { class: 'row end' }, btn('Abbrechen', () => dialog.close()), h('button', { class: 'primary' }, 'Übernehmen'))));
    input.select();
    dialog.addEventListener('close', () => resolve(result || null), { once: true });
  });
}
function confirmBox(title, note, yes) {
  return new Promise(resolve => {
    let result = false;
    showDialog(h('h2', {}, title), h('p', {}, note), h('div', { class: 'row end' }, btn('Abbrechen', () => dialog.close()),
      btn(yes, () => { result = true; dialog.close(); }, 'primary')));
    dialog.addEventListener('close', () => resolve(result), { once: true });
  });
}
const notice = (title, note) => showDialog(h('h2', {}, title), h('p', {}, note), h('div', { class: 'row end' }, btn('Schließen', () => dialog.close(), 'primary')));

// ---------- conditions and keys ----------

async function newKey(then) {
  const name = await askText('Neuer Schlüssel', '', 'Ein kurzer Name wie „hat_schluessel“. Der Spieler sieht ihn nie.');
  if (!name) return;
  const k = Story.slug(name);
  change(() => { S().keys[k] ??= ''; then(k); });
}

// A list that offers all keys, grouped. withAuto: also "talked to ...", "event done" and "asked ..."
function keySelect(label, withAuto, onpick) {
  const s = S(), group = (name, keys) => keys.length > 0 && h('optgroup', { label: name }, keys.map(k => h('option', { value: k }, keyLabel(k))));
  const asked = s.people.flatMap(p => p.conversations.flatMap(c => c.topics.map(t => Story.talkKey('asked', p, c, t))));
  return h('select', { class: 'add', 'aria-label': label, onchange: e => {
    const k = e.target.value;
    e.target.value = '';
    if (k === '+new') newKey(onpick); else if (k) change(() => onpick(k));
  } },
    h('option', { value: '' }, label), h('option', { value: '+new' }, 'Neuer Schlüssel …'), group('Schlüssel', Object.keys(s.keys)),
    withAuto && [group('Gesprochen mit', s.people.map(p => 'talked:' + p.id)), group('Ereignis erlebt', s.events.map(e => 'done:' + e.id)), group('Gefragt', asked)]);
}

const chip = (cls, before, k, remove) => h('span', { class: 'chip ' + cls, title: S().keys[k] || keyLabel(k) }, before, keyLabel(k),
  remove && h('button', { type: 'button', 'aria-label': 'Entfernen: ' + keyLabel(k), onclick: remove }, '×'));

function conditionEditor(obj, label) {
  const w = obj.when, drop = (f, k) => () => change(() => { w[f] = w[f].filter(x => x !== k); });
  const add = f => k => { if (!w[f].includes(k)) w[f].push(k); };
  const empty = !w.all.length && !w.any.length && !w.none.length;
  return h('div', { class: 'condition' }, h('span', { class: 'label' }, label),
    empty && h('span', { class: 'chip always' }, 'immer'),
    w.all.map(k => chip('all', '', k, drop('all', k))),
    w.any.map((k, i) => chip('any', i ? 'oder ' : 'eins von: ', k, drop('any', k))),
    w.none.map(k => chip('none', 'nicht ', k, drop('none', k))),
    keySelect('+ wenn …', true, add('all')), keySelect('+ wenn nicht …', true, add('none')), keySelect('+ eins von …', true, add('any')));
}

function givesEditor(obj, label = 'Vergibt') {
  const drop = (f, k) => () => change(() => { obj[f] = obj[f].filter(x => x !== k); });
  return h('div', { class: 'condition' }, h('span', { class: 'label' }, label),
    obj.gives.map(k => chip('gives', '', k, drop('gives', k))), obj.removes.map(k => chip('none', 'nimmt weg: ', k, drop('removes', k))),
    keySelect('+ Schlüssel geben', false, k => { if (!obj.gives.includes(k)) obj.gives.push(k); }),
    keySelect('+ wegnehmen', false, k => { if (!obj.removes.includes(k)) obj.removes.push(k); }));
}

// ---------- spoken lines ----------

function linesEditor(lines, person) {
  const base = person ? ['npc', 'player', 'think', 'narrator'] : ['narrator', 'think', 'player'];
  const others = S().people.filter(p => p.id !== person?.id);
  const box = h('div', { class: 'lines' });
  const insert = (at, who) => { change(() => { lines.splice(at, 0, { who, text: '' }); }); };
  const nextWho = i => person ? (lines[i]?.who === 'npc' ? 'player' : 'npc') : lines[i]?.who || 'narrator';
  lines.forEach((l, i) => box.append(h('div', { class: 'line who-' + (base.includes(l.who) ? l.who : 'npc') },
    h('select', { 'aria-label': 'Wer spricht', value: l.who, onchange: e => { const v = e.target.value; change(() => { l.who = v; }); } },
      base.map(w => h('option', { value: w }, speaker(w, person))), h('optgroup', { label: 'Andere Person' }, others.map(p => h('option', { value: p.id }, p.name)))),
    h('textarea', { rows: 1, value: l.text, 'aria-label': 'Text', 'data-edit': true, 'data-line': i, oninput: e => { l.text = e.target.value; typed(); },
      onkeydown: e => {
        if (e.key !== 'Enter' || e.shiftKey) return;
        e.preventDefault();
        const nth = [...document.querySelectorAll('[data-line]')].indexOf(e.target);
        insert(i + 1, nextWho(i));
        document.querySelectorAll('[data-line]')[nth + 1]?.focus();
      } }),
    h('span', { class: 'tools' }, order(lines, i), mini('×', 'Zeile löschen', () => change(() => { lines.splice(i, 1); }))))));
  box.append(btn('+ Zeile', () => insert(lines.length, nextWho(lines.length - 1)), 'quiet'));
  return box;
}

// ---------- AI author ----------

function aiBox(id, { title, placeholder, button, task, focus, chips = [] }) {
  const area = h('textarea', { id: 'ai-' + id, rows: 3, placeholder, value: ui.drafts[id] || '', 'aria-label': title,
    oninput: e => { ui.drafts[id] = e.target.value; saveUi(); } });
  return h('section', { class: 'ai' }, h('h3', {}, title), area,
    chips.length > 0 && h('div', { class: 'row' }, chips.map(c => btn(c, () => { area.value = ui.drafts[id] = c; saveUi(); area.focus(); }, 'quiet'))),
    h('div', { class: 'row' }, btn(button, () => runAi(task(area.value.trim()), focus), 'primary', { disabled: !AI.available }),
      !AI.available && h('span', { class: 'hint' }, 'Der KI-Autor läuft nur, wenn die Seite in Claude geöffnet ist.')));
}

// Shows "writing ..." with a stop button while work(options) runs.
async function withProgress(title, work) {
  const stop = new AbortController(), info = h('p', { class: 'hint', role: 'status' }, 'Claude denkt nach …');
  showDialog(h('h2', {}, title), h('div', { class: 'curtain' }), info, h('div', { class: 'row end' }, btn('Abbrechen', () => { stop.abort(); dialog.close(); })));
  dialog.oncancel = () => stop.abort();
  try {
    return await work({ signal: stop.signal, onText: ({ text }) => { info.textContent = `Claude schreibt … ${text.length.toLocaleString('de')} Zeichen`; } });
  } catch (e) {
    if (e?.code !== 'cancelled') notice('Das hat nicht geklappt', AI.message(e));
    return null;
  }
}

async function runAi(task, focus, previous) {
  const story = S(), id = Store.id;
  const raw = await withProgress('KI-Autor', o => AI.ask(AI.prompt(story, task, focus, previous), o));
  if (!raw || Store.id !== id) return;
  const items = AI.proposals(S(), raw);
  if (!items.length) return notice('Kein Vorschlag', raw.summary || 'Claude hat nichts Neues vorgeschlagen.');
  showProposals(raw, items, task, focus);
}

function readLines(lines, person) {
  return lines.map(l => h('p', { class: 'read who-' + l.who }, h('b', {}, speaker(l.who, person) + ': '), l.text));
}
function readTopics(c, person) {
  return c.topics.map(t => [h('h4', {}, '→ ' + t.label, t.gives.map(k => [' ', chip('gives', '', k)])), whenChips(t.when), readLines(t.lines, person)]);
}
function whenChips(w) {
  const all = [...w.all.map(k => chip('all', '', k)), ...w.any.map(k => chip('any', 'oder ', k)), ...w.none.map(k => chip('none', 'nicht ', k))];
  return all.length > 0 && h('p', { class: 'condition' }, h('span', { class: 'label' }, 'Wenn'), all);
}

function showProposals(raw, items, task, focus) {
  const kinds = { key: 'Schlüssel', person: 'Person', conv: 'Gespräch', event: 'Ereignis' };
  const row = i => {
    const person = i.kind === 'conv' ? { name: i.name } : undefined;
    const title = i.kind === 'key' ? `${i.id}: ${i.note}` : i.kind === 'person' ? i.name : i.kind === 'conv' ? `${i.name}, „${i.data.title}“` : i.data.name;
    const body = i.kind === 'person' ? [i.data.role && h('p', {}, i.data.role), i.data.description && h('p', {}, i.data.description), i.data.voice && h('p', {}, 'Sprechweise: ' + i.data.voice), i.data.when && whenChips(i.data.when)]
      : i.kind === 'conv' ? [whenChips(i.data.when), readLines(i.data.opening, person), readTopics(i.data, person), readLines(i.data.closing, person)]
      : i.kind === 'event' ? [whenChips(i.data.when), i.data.setting && h('p', { class: 'hint' }, i.data.setting), readLines(i.data.lines), i.data.gives.map(k => chip('gives', '', k))] : null;
    return h('div', { class: 'proposal' },
      h('input', { type: 'checkbox', checked: true, 'aria-label': 'Übernehmen: ' + title, onchange: e => { i.on = e.target.checked; } }),
      h('details', { open: i.kind !== 'key' && items.length < 5 }, h('summary', {}, h('small', {}, kinds[i.kind] + (i.isNew ? ', neu' : ', geändert')), title), body));
  };
  const wish = h('textarea', { id: 'aiWish', rows: 2, placeholder: 'Zum Beispiel: Sie soll misstrauischer sein und nichts über das Boot sagen.', 'aria-label': 'Änderungswunsch' });
  showDialog(h('h2', {}, 'Vorschlag von Claude'), raw.summary && h('p', {}, String(raw.summary)),
    h('div', { class: 'proposals' }, items.map(row)),
    h('label', { for: 'aiWish' }, 'Noch nicht ganz richtig?'), wish,
    h('div', { class: 'row end' }, btn('Verwerfen', () => dialog.close()),
      btn('Überarbeiten lassen', () => { if (wish.value.trim()) runAi(task, focus, { raw, wish: wish.value.trim() }); else wish.focus(); }),
      btn('Übernehmen', () => {
        dialog.close();
        change(() => AI.accept(S(), items));
        const p = items.find(i => i.on && (i.kind === 'person' || i.kind === 'conv')), e = items.find(i => i.on && i.kind === 'event');
        if (p) ui.person = p.kind === 'conv' ? p.person : p.id;
        if (e) ui.event = e.id;
        if (ui.tab === 'story') ui.tab = p ? 'people' : e ? 'events' : 'story';
        render();
      }, 'primary')));
}

// ---------- header ----------

const tabs = { story: 'Geschichte', people: 'Personen', events: 'Ereignisse', play: 'Spielen', check: 'Prüfen' };

function header() {
  const s = S(), text = { saved: 'Gespeichert', dirty: 'Nicht gespeichert', saving: 'Speichert …', error: status[1] }[status[0]];
  $('top').replaceChildren(
    h('div', { class: 'bar' },
      h('select', { id: 'storySelect', 'aria-label': 'Geschichte', value: Store.id || '', onchange: e => openStory(e.target.value) },
        !Store.stories.length && h('option', { value: '' }, 'Keine Geschichte'),
        Store.stories.map(x => h('option', { value: x.id }, x.id === Store.id && s ? s.title : x.title))),
      h('span', { class: 'status ' + status[0], role: 'status' }, s && text),
      h('span', { class: 'grow' }),
      mini('↶', 'Rückgängig', () => travel(undo, redo), !undo.length), mini('↷', 'Wiederholen', () => travel(redo, undo), !redo.length),
      btn('Verwalten', manage, 'onred')),
    s && h('nav', { class: 'scroll' }, Object.entries(tabs).map(([k, name]) =>
      h('button', { type: 'button', 'aria-current': ui.tab === k ? 'page' : undefined, onclick: () => go(k) }, name))));
}

function go(tab, more = {}) {
  Object.assign(ui, { tab }, more);
  if (tab !== 'play') Sound.stop();
  if (dialog.open) dialog.close();
  render();
  scrollTo(0, 0);
}

function openStory(id) {
  Store.flush().then(() => {
    undo = []; redo = []; play = { undo: [], fresh: new Set(), base: null, report: null };
    ui.story = id; ui.person = ui.event = null;
    Sound.stop();
    Store.open(id);
  });
}

async function addStory(data) {
  try { openStory(await Store.create(data)); } catch (e) { notice('Nicht gespeichert', e.message || 'Die Geschichte konnte nicht angelegt werden.'); }
}

const exportJson = () => JSON.stringify({ format: 'walking-story', version: 1, ...S() }, null, 2);
async function download() {
  const data = exportJson(), filename = Story.slug(S().title) + '.json';
  const downloads = window.claude?.use ? await claude.use('downloads') : null;
  if (downloads) { try { await downloads.save({ filename, data }); } catch (e) { if (e.code !== 'declined') notice('Export nicht möglich', 'Nutze stattdessen „JSON kopieren“.'); } return; }
  const a = h('a', { href: URL.createObjectURL(new Blob([data], { type: 'application/json' })), download: filename });
  a.click();
}

function manage() {
  const file = h('input', { type: 'file', id: 'importFile', accept: '.json,application/json', onchange: async e => {
    try {
      const data = JSON.parse(await e.target.files[0].text());
      if (!Array.isArray(data.people)) throw 0;
      dialog.close();
      addStory(data);
    } catch { notice('Import nicht möglich', 'Die Datei ist keine Geschichte aus diesem Editor.'); }
  } });
  const copy = btn('JSON kopieren', async () => { try { await navigator.clipboard.writeText(exportJson()); copy.textContent = 'Kopiert'; } catch { copy.textContent = 'Kopieren nicht erlaubt'; } });
  showDialog(h('h2', {}, 'Geschichten verwalten'),
    h('div', { class: 'row' }, btn('Neue Geschichte', async () => { const t = await askText('Titel der neuen Geschichte'); if (t) { ui.tab = 'story'; addStory({ title: t }); } }, 'primary'),
      S() && btn('Kopie anlegen', () => { dialog.close(); addStory({ ...S(), title: S().title + ' (Kopie)' }); })),
    S() && [h('h3', {}, 'Für das Spiel exportieren'), h('p', { class: 'hint' }, 'Eine JSON-Datei mit allen Personen, Gesprächen, Ereignissen und Bedingungen.'),
      h('div', { class: 'row' }, btn('Als Datei speichern', download), copy)],
    h('h3', {}, 'Importieren'), h('label', { for: 'importFile', class: 'hint' }, 'Eine exportierte JSON-Datei wird als neue Geschichte angelegt.'), file,
    S() && [h('h3', {}, 'Löschen'), btn(`„${S().title}“ löschen`, async () => {
      if (!await confirmBox('Geschichte löschen?', `„${S().title}“ wird mit allen Personen und Ereignissen endgültig gelöscht. Exportiere sie vorher, wenn du sie behalten willst.`, 'Endgültig löschen')) return;
      ui.story = null;
      await Store.remove(Store.id);
      const next = Store.stories[0];
      if (next) openStory(next.id); else render();
    })],
    h('div', { class: 'row end' }, btn('Schließen', () => dialog.close())));
}

// ---------- view: story ----------

function storyView() {
  const s = S(), usage = {};
  Story.eachKeyList(s, (o, f, kind) => o[f].forEach(k => { usage[k] ||= { gives: 0, removes: 0, needs: 0 }; usage[k][kind]++; }));
  return h('div', { class: 'page two' },
    h('div', {},
      h('h1', {}, 'Geschichte'),
      field('Titel', s, 'title'),
      field('Worum geht es? Auch das Geheimnis, das der Spieler erst am Ende kennt', s, 'premise', { area: true, rows: 7 }),
      field('Ton und Stil', s, 'tone', { area: true, rows: 2 }),
      field('Spielfigur', s.player, 'name'), field('Beschreibung der Spielfigur', s.player, 'description', { area: true, rows: 2 })),
    h('div', {},
      aiBox('story', {
        title: 'Geschichte weiterspinnen', button: 'Vorschläge holen', placeholder: 'Was soll passieren? Ein paar Stichworte reichen.',
        chips: ['Zwei neue Personen, die mehr wissen, als sie sagen', 'Ein Ereignis, das alles in ein anderes Licht rückt', 'Ein Gegenstand, den man finden kann, und wem man ihn zeigt'],
        task: t => `Spinne die Geschichte weiter. Schlage höchstens drei Personen (mit Gesprächen) und zwei Ereignisse vor und verknüpfe sie über Schlüssel mit dem, was es schon gibt.\nWunsch des Autors: ${t || 'Du hast freie Hand.'}`,
      }),
      h('h2', {}, 'Schlüssel'),
      h('p', { class: 'hint' }, 'Der unsichtbare Spielstand. Dass man mit jemandem gesprochen oder ein Ereignis erlebt hat, merkt sich das Spiel von selbst.'),
      h('div', { class: 'keys' }, Object.keys(s.keys).map(k => h('div', { class: 'key' },
        h('div', { class: 'row' }, h('b', {}, k), h('small', {}, `${usage[k]?.gives || 0}× vergeben, ${usage[k]?.needs || 0}× abgefragt`), h('span', { class: 'grow' }),
          mini('✎', 'Umbenennen', async () => { const n = await askText('Schlüssel umbenennen', k); if (n && Story.slug(n) !== k) change(() => Story.replaceKey(s, k, Story.slug(n))); }),
          mini('×', 'Löschen', async () => { if (!usage[k] || await confirmBox('Schlüssel löschen?', `„${k}“ wird aus allen Bedingungen entfernt.`, 'Löschen')) change(() => { Story.replaceKey(s, k, ''); delete s.keys[k]; }); })),
        h('input', { value: s.keys[k], placeholder: 'Was bedeutet dieser Schlüssel?', 'aria-label': 'Bedeutung von ' + k, 'data-edit': true, oninput: e => { s.keys[k] = e.target.value; typed(); } })))),
      btn('+ Schlüssel', () => newKey(() => {}), 'quiet')));
}

// ---------- view: people ----------

function sideList(items, current, onpick, add, extra) {
  const box = h('div', { class: 'items' });
  const fill = () => box.replaceChildren(...items.filter(i => (i.name + ' ' + (i.role || '') + ' ' + i.place).toLowerCase().includes(ui.filter.toLowerCase())).map(i =>
    h('button', { type: 'button', class: 'item', 'aria-current': i.id === current ? 'true' : undefined, onclick: () => { onpick(i.id); render(); } },
      extra(i), h('span', {}, h('b', {}, i.name || 'Ohne Namen'), h('small', {}, [i.role, i.place].filter(Boolean).join(', '))))));
  fill();
  return h('aside', {}, items.length > 7 && h('input', { type: 'search', placeholder: 'Suchen', 'aria-label': 'Suchen', value: ui.filter, oninput: e => { ui.filter = e.target.value; fill(); } }), box, add);
}
const places = () => h('datalist', { id: 'places' }, [...new Set([...S().people, ...S().events].map(x => x.place).filter(Boolean))].map(p => h('option', { value: p })));

function details(id, cls, summary, ...body) {
  return h('details', { class: cls, open: ui.open[id], id: 'd-' + id.replace(/\//g, '-'), ontoggle: e => { ui.open[id] = e.target.open; saveUi(); } }, h('summary', {}, summary), body);
}

function peopleView() {
  const s = S(), p = s.people.find(x => x.id === ui.person) || s.people[0];
  const add = btn('+ Person', async () => {
    const name = await askText('Name der neuen Person');
    if (name) change(() => { const n = Story.cleanPerson({ id: newId(name, s.people.map(x => x.id)), name }); s.people.push(n); ui.person = n.id; });
  }, 'quiet');
  const list = sideList(s.people, p?.id, id => { ui.person = id; }, add, i => avatar(i));
  if (!p) return h('div', { class: 'page side' }, list, h('div', {}, h('h1', {}, 'Noch keine Personen'), h('p', {}, 'Leg die erste an oder lass dir unter „Geschichte“ welche vorschlagen.')));
  const i = s.people.indexOf(p);
  return h('div', { class: 'page side' }, list, h('div', { class: 'editor' }, places(),
    h('div', { class: 'title' }, avatar(p, 'big'), h('h1', {}, p.name || 'Ohne Namen'), h('span', { class: 'grow' }), order(s.people, i),
      mini('×', 'Person löschen', async () => { if (await confirmBox('Person löschen?', `${p.name} wird mit allen Gesprächen gelöscht. Du kannst das rückgängig machen.`, 'Löschen')) change(() => { s.people.splice(i, 1); ui.person = null; }); })),
    h('div', { class: 'grid' }, field('Name', p, 'name'), field('Rolle', p, 'role'), field('Ort', p, 'place', { list: 'places' })),
    field('Charakter: Wer ist das, was will die Person, was verschweigt sie?', p, 'description', { area: true }),
    field('Sprechweise', p, 'voice'),
    conditionEditor(p, 'Steht in der Welt'),
    aiBox('person-' + p.id, {
      title: `Gespräch mit ${p.name} schreiben lassen`, button: 'Gespräch schreiben', focus: { person: p.id },
      placeholder: 'Themen in Stichworten, zum Beispiel: der Schlüssel vom Strand, der Streit am Vorabend, sie wechselt dreimal das Thema',
      task: t => `Schreibe Gespräche für die Person "${p.id}" (${p.name}). Halte dich an Beschreibung und Sprechweise. ${p.conversations.length ? 'Ergänze die vorhandenen Gespräche oder ändere sie, wenn es nötig ist.' : 'Schreibe ein erstes Gespräch (once=true) und eines für später (once=false).'} Gib nur diese Person und nötige neue Schlüssel an.\nThemen und Wünsche des Autors: ${t || 'Du hast freie Hand.'}`,
    }),
    h('h2', {}, 'Gespräche'),
    h('p', { class: 'hint' }, 'Beim Ansprechen läuft das erste Gespräch von oben, dessen Bedingung passt.'),
    p.conversations.map((c, n) => conversationCard(p, c, n)),
    btn('+ Gespräch', () => change(() => {
      const c = Story.cleanConversation({ id: newId('gespraech', p.conversations.map(x => x.id)), title: p.conversations.length ? 'Weiteres Gespräch' : 'Erstes Gespräch', once: !p.conversations.length, opening: [{ who: 'npc', text: '' }] });
      p.conversations.push(c);
      ui.open[p.id + '/' + c.id] = true;
    }))));
}

function conversationCard(p, c, n) {
  const id = p.id + '/' + c.id, first = c.opening[0];
  const starts = who => change(() => { if (first) first.who = who; else c.opening.push({ who, text: '' }); });
  return details(id, 'conv', [h('b', {}, c.title || 'Ohne Titel'), h('small', {}, `${c.topics.length === 1 ? '1 Auswahlmöglichkeit' : c.topics.length + ' Auswahlmöglichkeiten'}${c.once ? ', einmalig' : ''}`)],
    h('div', { class: 'row' }, h('span', { class: 'grow' }), order(p.conversations, n),
      btn('Von Claude überarbeiten', async () => { const w = await askText(`„${c.title}“ überarbeiten`, '', 'Was soll anders werden?'); if (w) runAi(`Überarbeite das Gespräch "${c.id}" der Person "${p.id}" (${p.name}). Behalte die ids bei. Gib nur dieses Gespräch an.\nWunsch des Autors: ${w}`, { person: p.id }); }, 'quiet', { disabled: !AI.available }),
      mini('×', 'Gespräch löschen', () => change(() => { p.conversations.splice(n, 1); }))),
    field('Titel (nur für dich)', c, 'title'),
    conditionEditor(c, 'Kommt dran'),
    h('div', { class: 'row' }, check('Einmalig', c, 'once', 'Kommt nicht wieder, sobald alles Wichtige gefragt wurde'),
      h('span', { class: 'label' }, 'Zuerst spricht'),
      h('span', { class: 'switch' }, [['npc', p.name], ['player', S().player.name || 'Spieler']].map(([w, name]) =>
        h('button', { type: 'button', 'aria-pressed': String(first?.who === w), onclick: () => starts(w) }, name)))),
    h('h3', {}, 'Begrüßung'), linesEditor(c.opening, p), givesEditor(c, 'Nach der Begrüßung'),
    h('h3', {}, 'Was man fragen kann'),
    c.topics.map((t, i) => topicCard(p, c, t, i)),
    btn('+ Auswahl', async () => { const label = await askText('Neue Auswahl', '', 'Beschreibe die Absicht, nicht die wörtliche Rede. Zum Beispiel: Nach dem Schlüssel fragen'); if (label) change(() => {
      const t = Story.cleanConversation({ topics: [{ label, lines: [{ who: 'player', text: '' }, { who: 'npc', text: '' }] }] }).topics[0];
      t.id = newId(label, c.topics.map(x => x.id));
      c.topics.push(t);
      ui.open[id + '/' + t.id] = true;
    }); }, 'quiet'),
    h('h3', {}, 'Verabschiedung'), linesEditor(c.closing, p),
    h('h3', {}, 'Wenn man dasselbe Gespräch noch einmal beginnt'), linesEditor(c.again, p));
}

function topicCard(p, c, t, i) {
  return details(p.id + '/' + c.id + '/' + t.id, 'topic', [h('b', {}, t.label || 'Ohne Text'), t.gives.map(k => chip('gives', '', k))],
    h('div', { class: 'row' }, h('span', { class: 'grow' }), order(c.topics, i), mini('×', 'Auswahl löschen', () => change(() => { c.topics.splice(i, 1); }))),
    field('Auswahltext (Absicht, keine wörtliche Rede)', t, 'label'),
    conditionEditor(t, 'Wählbar'),
    linesEditor(t.lines, p),
    givesEditor(t),
    h('div', { class: 'row' }, check('Nur einmal wählbar', t, 'once'), check('Beendet das Gespräch', t, 'ends')));
}

// ---------- view: events ----------

const triggers = { area: 'Ort betreten', item: 'Gegenstand finden', auto: 'Startet von selbst' };
const styles = { cutscene: 'Szene mit Bild', thought: 'Gedanke der Spielfigur' };
const select = (label, obj, key, options) => { const id = 'f' + fieldCount++; return h('div', { class: 'field' }, h('label', { for: id }, label),
  h('select', { id, value: obj[key], onchange: e => { const v = e.target.value; change(() => { obj[key] = v; }); } }, Object.entries(options).map(([v, n]) => h('option', { value: v }, n)))); };
const picture = e => h('img', { class: 'picture', alt: e.setting || e.name, src: 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(e.picture) });

function eventsView() {
  const s = S(), e = s.events.find(x => x.id === ui.event) || s.events[0];
  const add = btn('+ Ereignis', async () => {
    const name = await askText('Name des neuen Ereignisses');
    if (name) change(() => { const n = Story.cleanEvent({ id: newId(name, s.events.map(x => x.id)), name, lines: [{ who: 'narrator', text: '' }] }); s.events.push(n); ui.event = n.id; });
  }, 'quiet');
  const list = sideList(s.events, e?.id, id => { ui.event = id; }, add, i => h('span', { class: 'kind' }, { area: 'Ort', item: 'Fund', auto: 'Auto' }[i.trigger]));
  if (!e) return h('div', { class: 'page side' }, list, h('div', {}, h('h1', {}, 'Noch keine Ereignisse'), h('p', {}, 'Ereignisse sind Orte, die man betritt, Gegenstände, die man findet, und Szenen, die von selbst starten.')));
  const i = s.events.indexOf(e);
  return h('div', { class: 'page side' }, list, h('div', { class: 'editor' }, places(),
    h('div', { class: 'title' }, h('h1', {}, e.name || 'Ohne Namen'), h('span', { class: 'grow' }), order(s.events, i),
      mini('×', 'Ereignis löschen', () => change(() => { s.events.splice(i, 1); ui.event = null; }))),
    h('div', { class: 'grid' }, field('Name', e, 'name'), select('Auslöser', e, 'trigger', triggers), select('Darstellung', e, 'style', styles),
      e.trigger !== 'auto' && field('Ort', e, 'place', { list: 'places' }), select('Hintergrundton', e, 'sound', Sound.names)),
    conditionEditor(e, 'Aktiv'),
    aiBox('event-' + e.id, {
      title: 'Szene schreiben lassen', button: 'Szene schreiben', focus: { event: e.id }, placeholder: 'Was passiert hier? Was soll der Spieler danach wissen?',
      task: t => `Schreibe das Ereignis "${e.id}" (${e.name}) neu aus, 2 bis 6 Zeilen, mit passendem "setting". Behalte trigger, place, when und gives bei, wenn der Wunsch nichts anderes sagt. Gib nur dieses Ereignis an.\nWunsch des Autors: ${t || 'Du hast freie Hand.'}`,
    }),
    h('h2', {}, 'Text'), linesEditor(e.lines), givesEditor(e),
    h('div', { class: 'row' }, e.trigger !== 'auto' && check('Kann sich wiederholen', e, 'repeat'), check('Beendet das Spiel', e, 'ending')),
    e.style === 'cutscene' && [h('h2', {}, 'Bild'), field('Was ist zu sehen?', e, 'setting', { area: true, rows: 2 }),
      e.picture && picture(e),
      h('div', { class: 'row' }, btn(e.picture ? 'Neu zeichnen' : 'Bild zeichnen lassen', () => paint(e), 'primary', { disabled: !AI.available }),
        e.picture && btn('Bild entfernen', () => change(() => { e.picture = ''; })))]));
}

async function paint(event) {
  const wish = event.picture ? await askText('Neu zeichnen', '', 'Was soll anders werden?') : '';
  if (wish === null) return;
  const svg = await withProgress('Bild zeichnen', o => AI.paint(S(), event, wish, o));
  if (!svg) return;
  dialog.close();
  const e = S().events.find(x => x.id === event.id);
  if (e) change(() => { e.picture = svg; });
}

// ---------- view: play ----------

const world = g => new Set([...Story.visiblePeople(S(), g.keys).map(p => p.id), ...Story.activeEvents(S(), g.keys).map(e => 'event:' + e.id)]);

// The saved game may refer to things that were deleted in the editor since.
function currentGame() {
  let g = ui.games[Store.id];
  const c = g?.current, p = c?.type === 'talk' && S().people.find(p => p.id === c.person);
  if (c && !(c.type === 'event' ? S().events.some(e => e.id === c.event) : p && p.conversations.some(x => x.id === c.conv))) g.current = null;
  if (!g) { g = ui.games[Store.id] = Story.newGame(S()); play.base = new Set(); markFresh(g); flow(g); }
  play.base ||= world(g);
  return g;
}

// Marks what is new in the overview since the player saw it the last time.
function markFresh(g) {
  if (g.current) return;
  const now = world(g);
  play.fresh = new Set([...now].filter(x => !play.base.has(x)));
  play.base = now;
}

// A scene that starts by itself waits in the overview as a button until it is played.
const waiting = g => g.current?.type === 'event' && !g.current.said.length;

function step(action) {
  const g = currentGame();
  play.undo.push(JSON.stringify(g));
  play.undo = play.undo.slice(-300);
  action(g);
  flow(g);
  markFresh(g);
  saveUi();
  render();
}
// Saves the player empty clicks: shows the first line at once, and the questions together with the last line.
function flow(g) {
  const c = g.current;
  if (!c || waiting(g) && S().events.find(e => e.id === c.event).trigger === 'auto') return;
  if (!c.said.length) Story.next(S(), g);
  if (c.type !== 'talk' || c.queue.length) return;
  const conv = S().people.find(p => p.id === c.person).conversations.find(x => x.id === c.conv);
  if (c.phase === 'opening' && conv.topics.length) Story.settle(S(), g);
  if (c.phase === 'topic' && !conv.topics.find(t => t.id === c.topic)?.ends) Story.settle(S(), g);
}
const goOn = () => step(g => {
  if (!g.current.queue.length) Story.settle(S(), g);
  if (g.current?.said.length) Story.next(S(), g);
});

// Goes back to the moment before the running conversation or scene.
function backToList() {
  let g;
  do g = JSON.parse(play.undo.pop()); while (play.undo.length && g.current && !waiting(g));
  ui.games[Store.id] = g;
  play.fresh = new Set();
  play.base = null;
  saveUi();
  render();
}

function restart() {
  play.undo = [];
  ui.games[Store.id] = null;
  currentGame();
  saveUi();
  render();
}

function missing(when, keys) {
  return [...when.all.filter(k => !keys[k]).map(k => chip('all', 'fehlt: ', k)), ...when.none.filter(k => keys[k]).map(k => chip('none', 'stört: ', k)),
    ...(when.any.length && !when.any.some(k => keys[k]) ? when.any.map(k => chip('any', 'oder: ', k)) : [])];
}

function playView() {
  const s = S(), g = currentGame();
  const running = g.current && !waiting(g);
  const e = running && g.current.type === 'event' && s.events.find(x => x.id === g.current.event);
  if (e && ui.sound) Sound.play(e.sound); else Sound.stop();
  return h('div', { class: 'page play' }, h('div', { class: 'stage' + (running ? ' on' : '') }, g.over ? overView() : running ? talkView(s, g, e) : worldView(s, g)), debugView(s, g));
}

function overView() {
  return h('div', { class: 'over' }, h('h1', {}, 'Ende'), h('p', {}, 'Du hast die Geschichte zu Ende gespielt.'), h('div', { class: 'row' }, btn('Noch einmal spielen', restart, 'primary')));
}

// The overview: what the player can do right now, as a list of buttons.
function worldView(s, g) {
  const entry = (icon, name, note, fresh, onclick, cls = '') => h('button', { type: 'button', class: 'actor ' + cls, onclick }, icon,
    h('span', {}, h('b', {}, name), h('small', {}, note)), fresh && h('em', {}, 'neu'));
  if (waiting(g)) {
    const e = s.events.find(x => x.id === g.current.event), name = e.style === 'thought' ? 'Gedanke' : 'Cutscene';
    return [h('h1', {}, 'Als Nächstes'), h('div', { class: 'choices one' },
      entry(h('span', { class: 'kind' }, '▶'), e.name, name + ' abspielen', false, () => step(g => Story.next(s, g)), 'primary')),
      h('p', { class: 'hint' }, 'Danach geht es in der Spielwelt weiter.')];
  }
  const all = Story.visiblePeople(s, g.keys), people = all.filter(p => Story.conversationFor(p, g.keys)), silent = all.filter(p => !people.includes(p));
  const events = Story.activeEvents(s, g.keys);
  return [
    h('h1', {}, 'Mit wem sprichst du?'),
    people.length ? h('div', { class: 'choices list' }, people.map(p => entry(avatar(p), p.name, [p.role, p.place].filter(Boolean).join(', '), play.fresh.has(p.id), () => step(g => Story.talk(s, g, p.id)))))
      : h('p', {}, 'Gerade ist niemand ansprechbar.'),
    silent.length > 0 && h('p', { class: 'hint' }, 'Da, aber ohne passendes Gespräch: ' + silent.map(p => p.name).join(', ')),
    events.length > 0 && [h('h2', {}, 'Orte und Gegenstände'), h('div', { class: 'list' }, events.map(e =>
      entry(h('span', { class: 'kind' }, e.trigger === 'item' ? 'Fund' : 'Ort'), e.name, [e.trigger === 'item' ? 'Ansehen' : 'Hingehen', e.place].filter(Boolean).join(', '), play.fresh.has('event:' + e.id), () => step(g => Story.startEvent(s, g, e.id)))))],
    !people.length && !events.length && h('p', {}, 'Hier geht die Geschichte noch nicht weiter. Unter „Prüfen“ siehst du, ob etwas fehlt.')];
}

function talkView(s, g, e) {
  const c = g.current, person = c.type === 'talk' && s.people.find(p => p.id === c.person), conv = person && person.conversations.find(x => x.id === c.conv);
  const said = c.said, last = said.length - 1;
  const lines = said.map((l, i) => h('p', { class: `say who-${l.who}${i === last ? ' now' : ''}` },
    (i === 0 || said[i - 1].who !== l.who) && l.who !== 'narrator' && h('b', {}, speaker(l.who, person)), l.text));
  const menu = c.type === 'talk' && c.phase === 'topics';
  const box = h('div', { class: 'transcript', id: 'transcript', role: 'log' }, lines);
  requestAnimationFrame(() => { box.scrollTop = box.scrollHeight; });
  const topics = menu ? Story.topicsFor(person, conv, g.keys) : [];
  return [
    e ? h('div', { class: 'scene ' + e.style }, e.picture && e.style === 'cutscene' ? picture(e) : e.style === 'cutscene' && h('div', { class: 'curtain' }, h('span', {}, e.setting || e.name)))
      : h('div', { class: 'title' }, avatar(person, 'big'), h('div', {}, h('h1', {}, person.name), h('small', {}, person.role))),
    box,
    menu ? h('div', { class: 'choices' }, topics.map((t, i) => btn([h('kbd', {}, i + 1), t.label], () => step(g => { Story.ask(s, g, t.id); Story.next(s, g); }))),
      btn('Sich verabschieden', () => step(g => { Story.leave(s, g); if (g.current?.type === 'talk') Story.next(s, g); }), 'bye'))
      : h('div', { class: 'choices' }, btn(['Weiter', h('kbd', {}, 'Leertaste')], goOn, 'primary')),
  ];
}

document.addEventListener('keydown', e => {
  if (ui.tab !== 'play' || dialog.open || !S() || e.ctrlKey || e.metaKey || e.altKey || e.target.closest('input,textarea,select,summary')) return;
  const buttons = document.querySelectorAll('.choices button');
  if (!buttons.length) return;
  if (e.key === ' ' && buttons[0].matches('.primary')) { e.preventDefault(); buttons[0].click(); }
  if (/^[1-9]$/.test(e.key) && !buttons[0].matches('.primary')) buttons[+e.key - 1]?.click();
});

function debugView(s, g) {
  const hidden = [...s.people.filter(p => !Story.holds(p.when, g.keys)).map(p => [p.name, p.when]),
    ...s.events.filter(e => !Story.holds(e.when, g.keys) && !g.keys['done:' + e.id]).map(e => [e.name, e.when])];
  const c = g.current;
  const toggle = k => h('label', { class: 'check', title: s.keys[k] }, h('input', { type: 'checkbox', checked: g.keys[k] === true, disabled: !!c, onchange: e => { const on = e.target.checked; step(g => { Story.setKey(g, k, on); Story.runAutos(s, g); }); } }), keyLabel(k));
  const trail = g.trail.filter(t => !/^(open|had):/.test(t.key)).slice(-12).reverse();
  return h('aside', { class: 'debug' },
    h('div', { class: 'row' }, btn('Schritt zurück', () => { ui.games[Store.id] = JSON.parse(play.undo.pop()); play.fresh = new Set(); play.base = null; saveUi(); render(); }, '', { disabled: !play.undo.length }),
      g.current && !waiting(g) && btn('Zur letzten Übersicht', backToList, '', { disabled: !play.undo.length }), btn('Von vorn', restart),
      h('label', { class: 'check' }, h('input', { type: 'checkbox', checked: ui.sound, onchange: e => { ui.sound = e.target.checked; saveUi(); render(); } }), 'Ton')),
    c && btn(waiting(g) ? 'Diese Szene bearbeiten' : 'Diese Stelle bearbeiten', () => {
      if (c.type === 'event') return go('events', { event: c.event });
      const id = c.person + '/' + c.conv;
      ui.open[id] = true;
      if (c.topic) ui.open[id + '/' + c.topic] = true;
      go('people', { person: c.person });
      $('d-' + (c.topic ? id + '/' + c.topic : id).replace(/\//g, '-'))?.scrollIntoView({ block: 'center' });
    }),
    h('h3', {}, 'Zuletzt passiert'), trail.length ? h('ul', {}, trail.map(t => h('li', { class: t.on ? '' : 'off' }, (t.on ? '' : 'weg: ') + keyLabel(t.key)))) : h('p', { class: 'hint' }, 'Noch nichts.'),
    details('play-keys', '', 'Schlüssel von Hand setzen', c && h('p', { class: 'hint' }, 'Geht, sobald das Gespräch zu Ende ist.'), h('div', { class: 'toggles' }, Object.keys(s.keys).map(toggle))),
    details('play-hidden', '', `Noch verborgen (${hidden.length})`, hidden.map(([name, when]) => h('p', { class: 'condition' }, h('b', {}, name), missing(when, g.keys)))));
}

// ---------- view: check ----------

function checkView() {
  const s = S(), found = Story.check(s), endings = s.events.filter(e => e.ending).length, r = play.report;
  const jump = w => {
    if (!w) return;
    if (w.key) return go('story');
    if (w.event) return go('events', { event: w.event });
    const id = [w.person, w.conv, w.topic].filter(Boolean);
    id.forEach((_, i) => { if (i) ui.open[id.slice(0, i + 1).join('/')] = true; });
    go('people', { person: w.person });
    if (w.conv) $('d-' + id.join('-'))?.scrollIntoView({ block: 'center' });
  };
  const finding = f => h('button', { type: 'button', class: 'finding ' + f.level, onclick: () => jump(f.where) }, h('small', {}, f.level === 'error' ? 'Fehler' : 'Hinweis'), f.text);
  const never = r && [
    ...s.people.flatMap(p => p.conversations.flatMap(c => [
      !r.seen[Story.talkKey('open', p, c)] && [`Gespräch „${c.title}“ mit ${p.name}`, { person: p.id, conv: c.id }],
      ...c.topics.map(t => !r.seen[Story.talkKey('asked', p, c, t)] && [`Auswahl „${t.label}“ bei ${p.name}`, { person: p.id, conv: c.id, topic: t.id }])])),
    ...s.events.map(e => !r.seen['done:' + e.id] && [`Ereignis „${e.name}“`, { event: e.id }])].filter(Boolean);
  return h('div', { class: 'page two' },
    h('div', {}, h('h1', {}, 'Prüfen'), h('p', { class: 'hint' }, 'Sucht nach fehlenden Schlüsseln, Unerreichbarem und leeren Texten.'),
      found.length ? found.map(finding) : h('p', { class: 'good' }, 'Keine Fehler in der Spiellogik gefunden.')),
    h('div', {}, h('h2', {}, 'Zufallsspieler'), h('p', { class: 'hint' }, 'Spielt die Geschichte 200-mal mit zufälligen Entscheidungen und zeigt Sackgassen.'),
      btn('200 Spiele durchlaufen lassen', () => { play.report = Story.simulate(s); render(); }, 'primary'),
      r && [endings ? h('p', { class: 'result' }, h('b', {}, `${r.ended} von ${r.runs}`), ' Spielen haben ein Ende erreicht.') : h('p', {}, 'Kein Ereignis ist als Spielende markiert.'),
        endings > 0 && r.ended < r.runs && h('p', {}, 'In den übrigen Spielen kam der Spieler nicht weiter. Das ist wahrscheinlich eine Sackgasse.'),
        h('p', {}, `Im Schnitt ${Math.round(r.steps / r.runs)} Entscheidungen pro Spiel.`),
        never.length ? [h('h3', {}, 'In keinem Spiel gesehen'), never.map(([t, w]) => finding({ level: 'warning', text: t, where: w }))] : h('p', { class: 'good' }, 'Alle Gespräche, Auswahlmöglichkeiten und Ereignisse kamen vor.')]));
}

// ---------- drawing ----------

const views = { story: storyView, people: peopleView, events: eventsView, play: playView, check: checkView };

function render() {
  if (!booted) return;
  header();
  saveUi();
  fieldCount = 0;
  const y = scrollY, side = document.querySelector('.items')?.scrollTop;
  if (!S()) {
    $('main').replaceChildren(Store.id || Store.stories.length ? h('p', { class: 'wait' }, 'Geschichte wird geladen …')
      : h('div', { class: 'empty' }, h('h1', {}, 'Der Vorhang ist noch zu'), h('p', {}, 'Leg eine neue Geschichte an oder importiere eine vorhandene JSON-Datei.'), h('div', { class: 'row' }, btn('Geschichte anlegen', manage, 'primary'))));
    return;
  }
  $('main').replaceChildren(views[ui.tab]());
  if (side) document.querySelector('.items').scrollTop = side;
  scrollTo(0, y);
}

Store.init({
  onStatus: (kind, text = '') => { status = [kind, text]; if (booted) header(); if (kind === 'error' && !S()) $('main').replaceChildren(h('p', { class: 'wait' }, text)); },
  onChange: kind => {
    if (kind === 'first') {
      booted = true;
      const id = Store.stories.some(s => s.id === ui.story) ? ui.story : Store.stories[0]?.id;
      if (id) return Store.open(id);
      return render();
    }
    if (kind === 'list') { if (!Store.id) render(); else if (!document.activeElement?.closest('#top')) header(); return; }
    if (kind === 'open') { ui.story = Store.id; return render(); }
    // A change from outside: never redraw under the hands of the author.
    if (dialog.open) renderLater = true;
    else if (document.activeElement?.closest('[data-edit]')) document.activeElement.addEventListener('blur', () => setTimeout(render), { once: true });
    else render();
  },
}).then(r => { local = r.local; });
AI.init().then(ok => { if (ok && booted && S() && !document.activeElement?.closest('[data-edit]')) render(); });
addEventListener('pagehide', () => Store.flush());
addEventListener('visibilitychange', () => { if (document.hidden) Store.flush(); });
