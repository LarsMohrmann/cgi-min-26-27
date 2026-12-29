// Story logic of the walking simulator. No user interface in here, so it can be ported to the game 1:1.
//
// A story has people and events. The whole progress of a game is a set of keys (plain strings).
// Conditions ("when") only look at keys: { all: [...], any: [...], none: [...] }
//
// Keys that are set automatically:
//   talked:<person>                      the player finished a conversation with this person
//   open:<person>/<conversation>         this conversation was started at least once
//   had:<person>/<conversation>          a "once" conversation is finished and does not come back
//   asked:<person>/<conversation>/<topic>
//   done:<event>
const Story = (() => {
  const list = v => Array.isArray(v) ? v : [];
  const has = (keys, k) => keys[k] === true;

  // ---------- conditions ----------

  function holds(when, keys) {
    const w = when || {};
    return list(w.all).every(k => has(keys, k))
      && list(w.none).every(k => !has(keys, k))
      && (list(w.any).length === 0 || list(w.any).some(k => has(keys, k)));
  }

  // ---------- what is in the world right now ----------

  const talkKey = (kind, p, c, t) => kind + ':' + p.id + '/' + c.id + (t ? '/' + t.id : '');
  const visiblePeople = (story, keys) => story.people.filter(p => holds(p.when, keys));

  // The first conversation in the list that fits is used.
  const conversationFor = (person, keys) =>
    person.conversations.find(c => holds(c.when, keys) && !(c.once && has(keys, talkKey('had', person, c))));

  const topicsFor = (person, conv, keys) =>
    conv.topics.filter(t => holds(t.when, keys) && !(t.once && has(keys, talkKey('asked', person, conv, t))));

  const eventActive = (e, keys) => holds(e.when, keys) && (!has(keys, 'done:' + e.id) || (e.repeat && e.trigger !== 'auto'));
  const activeEvents = (story, keys) => story.events.filter(e => e.trigger !== 'auto' && eventActive(e, keys));

  // ---------- playing ----------
  // game.current is the running conversation or event:
  // { type, person, conv, event, queue: lines to come, said: lines already shown, effect, phase }

  function newGame(story) {
    const game = { keys: {}, trail: [], current: null, over: false };
    runAutos(story, game);
    return game;
  }

  function setKey(game, k, on = true) {
    if (has(game.keys, k) === on) return;
    if (on) game.keys[k] = true; else delete game.keys[k];
    game.trail.push({ key: k, on });
  }

  function apply(game, thing) {
    list(thing.gives).forEach(k => setKey(game, k));
    list(thing.removes).forEach(k => setKey(game, k, false));
  }

  const findPerson = (story, id) => story.people.find(p => p.id === id);
  const findEvent = (story, id) => story.events.find(e => e.id === id);
  function currentTalk(story, game) {
    const person = findPerson(story, game.current.person);
    return { person, conv: person.conversations.find(c => c.id === game.current.conv) };
  }

  function talk(story, game, personId) {
    const person = findPerson(story, personId);
    const conv = conversationFor(person, game.keys);
    if (!conv) return;
    const again = has(game.keys, talkKey('open', person, conv));
    let lines = conv.opening;
    if (again && (conv.again.length || conv.once)) lines = conv.again;
    game.current = { type: 'talk', person: person.id, conv: conv.id, queue: [...lines], said: [], phase: 'opening' };
    if (!game.current.queue.length) settle(story, game);
  }

  function startEvent(story, game, eventId) {
    const e = findEvent(story, eventId);
    game.current = { type: 'event', event: e.id, queue: [...e.lines], said: [], phase: 'event' };
    if (!game.current.queue.length) settle(story, game);
  }

  // Shows the next line. After the last line its effect happens.
  function next(story, game) {
    const c = game.current;
    if (!c) return;
    if (c.queue.length) c.said.push(c.queue.shift());
  }

  // Called when all lines are read.
  function settle(story, game) {
    const c = game.current;
    if (!c || c.queue.length) return;
    if (c.type === 'event') {
      const e = findEvent(story, c.event);
      apply(game, e);
      setKey(game, 'done:' + e.id);
      game.current = null;
      if (e.ending) game.over = true;
      runAutos(story, game);
      return;
    }
    const { person, conv } = currentTalk(story, game);
    if (c.phase === 'opening') {
      setKey(game, talkKey('open', person, conv));
      apply(game, conv);
      c.phase = 'topics';
      if (!conv.topics.length) leave(story, game);
    } else if (c.phase === 'topic') {
      const topic = conv.topics.find(t => t.id === c.topic);
      setKey(game, talkKey('asked', person, conv, topic));
      apply(game, topic);
      c.phase = 'topics';
      if (topic.ends) leave(story, game);
    } else if (c.phase === 'closing') {
      finishTalk(story, game);
    }
  }

  function ask(story, game, topicId) {
    const { conv } = currentTalk(story, game);
    const topic = conv.topics.find(t => t.id === topicId);
    game.current.phase = 'topic';
    game.current.topic = topic.id;
    game.current.queue = [...topic.lines];
    if (!topic.lines.length) settle(story, game);
  }

  function leave(story, game) {
    const { conv } = currentTalk(story, game);
    game.current.phase = 'closing';
    game.current.queue = [...conv.closing];
    if (!conv.closing.length) finishTalk(story, game);
  }

  function finishTalk(story, game) {
    const { person, conv } = currentTalk(story, game);
    // A "once" conversation stays available while a question that gives a key is still open.
    if (conv.once && !keyStillOpen(person, conv, game.keys)) setKey(game, talkKey('had', person, conv));
    setKey(game, 'talked:' + person.id);
    game.current = null;
    runAutos(story, game);
  }

  // Can the player still get a new key by asking on, maybe through several follow-up questions?
  function keyStillOpen(person, conv, keys) {
    const later = { ...keys };
    for (let i = 0; i <= conv.topics.length; i++) {
      for (const t of topicsFor(person, conv, later)) {
        if (t.gives.some(k => !has(keys, k))) return true;
        later[talkKey('asked', person, conv, t)] = true;
      }
    }
    return false;
  }

  // Events without a place start by themselves as soon as their condition holds.
  function runAutos(story, game) {
    if (game.current || game.over) return;
    const e = story.events.find(e => e.trigger === 'auto' && eventActive(e, game.keys));
    if (e) startEvent(story, game, e.id);
  }

  // ---------- cleaning up data (AI answers, imported files) ----------

  const text = v => v === undefined || v === null ? '' : String(v);
  const strings = v => [...new Set(list(v).map(text).map(s => s.trim()).filter(Boolean))];
  const slug = v => text(v).toLowerCase().replace(/ä/g, 'ae').replace(/ö/g, 'oe').replace(/ü/g, 'ue').replace(/ß/g, 'ss')
    .normalize('NFD').replace(/[^a-z0-9]+/g, '_').replace(/^_+|_+$/g, '').slice(0, 40) || 'x';
  const cond = w => ({ all: strings(w?.all), any: strings(w?.any), none: strings(w?.none) });
  const lines = (v, fallback) => list(v).map(l => typeof l === 'string' ? { who: fallback, text: l } : { who: text(l?.who) || fallback, text: text(l?.text) });

  function uniqueIds(items) {
    const seen = new Set();
    for (const item of items) {
      let id = item.id, n = 2;
      while (seen.has(id)) id = item.id + '_' + n++;
      item.id = id;
      seen.add(id);
    }
    return items;
  }

  const cleanTopic = t => ({
    id: slug(t.id || t.label), label: text(t.label), when: cond(t.when), lines: lines(t.lines, 'npc'),
    gives: strings(t.gives), removes: strings(t.removes), once: t.once !== false, ends: t.ends === true,
  });
  const cleanConversation = c => ({
    id: slug(c.id || c.title), title: text(c.title), when: cond(c.when), once: c.once === true,
    opening: lines(c.opening, 'npc'), topics: uniqueIds(list(c.topics).map(cleanTopic)),
    closing: lines(c.closing, 'npc'), again: lines(c.again, 'npc'), gives: strings(c.gives), removes: strings(c.removes),
  });
  const cleanPerson = p => ({
    id: slug(p.id || p.name), name: text(p.name), role: text(p.role), place: text(p.place), description: text(p.description),
    voice: text(p.voice), when: cond(p.when), conversations: uniqueIds(list(p.conversations).map(cleanConversation)),
  });
  const cleanEvent = e => ({
    id: slug(e.id || e.name), name: text(e.name), trigger: ['area', 'item', 'auto'].includes(e.trigger) ? e.trigger : 'area',
    style: e.style === 'thought' ? 'thought' : 'cutscene', place: text(e.place), setting: text(e.setting),
    picture: text(e.picture), sound: text(e.sound), when: cond(e.when), lines: lines(e.lines, 'narrator'),
    gives: strings(e.gives), removes: strings(e.removes), repeat: e.repeat === true, ending: e.ending === true,
  });
  function cleanStory(s) {
    const keys = {};
    for (const [k, v] of Object.entries(s.keys || {})) keys[text(k).trim()] = text(v);
    const story = {
      title: text(s.title) || 'Ohne Titel', premise: text(s.premise), tone: text(s.tone),
      player: { name: text(s.player?.name), description: text(s.player?.description) }, keys,
      people: uniqueIds(list(s.people).map(cleanPerson)), events: uniqueIds(list(s.events).map(cleanEvent)),
    };
    registerKeys(story);
    return story;
  }

  // ---------- looking at the whole story ----------

  // Calls visit(owner, field) for every list of keys in the story.
  function eachKeyList(story, visit) {
    const both = (o, where) => {
      ['all', 'any', 'none'].forEach(f => visit(o.when, f, 'needs', where));
      ['gives', 'removes'].forEach(f => o[f] && visit(o, f, f, where));
    };
    for (const p of story.people) {
      both(p, { person: p.id });
      for (const c of p.conversations) {
        both(c, { person: p.id, conv: c.id });
        for (const t of c.topics) both(t, { person: p.id, conv: c.id, topic: t.id });
      }
    }
    for (const e of story.events) both(e, { event: e.id });
  }

  const isAuto = k => /^(talked|open|had|asked|done):/.test(k);

  // Every key that is used somewhere gets an entry in story.keys.
  function registerKeys(story) {
    eachKeyList(story, (o, f) => o[f].forEach(k => { if (!isAuto(k) && !(k in story.keys)) story.keys[k] = ''; }));
  }

  function replaceKey(story, from, to) {
    eachKeyList(story, (o, f) => {
      if (o[f].includes(from)) o[f] = [...new Set(o[f].map(k => k === from ? to : k).filter(Boolean))];
    });
    if (from in story.keys) {
      const note = story.keys[from];
      delete story.keys[from];
      if (to && !(to in story.keys)) story.keys[to] = note;
    }
  }

  // Which things can be reached at all? Ignores "none" and "removes", so what is missing here can never happen.
  function reachable(story) {
    const keys = {}, seen = new Set();
    const ok = w => holds({ all: w.all, any: w.any }, keys);
    let before;
    const add = (id, thing, own) => { seen.add(id); list(thing.gives).concat(own).forEach(k => { keys[k] = true; }); };
    do {
      before = Object.keys(keys).length + seen.size;
      for (const p of story.people) if (ok(p.when)) {
        seen.add(p.id);
        for (const c of p.conversations) if (ok(c.when)) {
          add(p.id + '/' + c.id, c, [talkKey('open', p, c), talkKey('had', p, c), 'talked:' + p.id]);
          for (const t of c.topics) if (ok(t.when)) add(p.id + '/' + c.id + '/' + t.id, t, [talkKey('asked', p, c, t)]);
        }
      }
      for (const e of story.events) if (ok(e.when)) add('event:' + e.id, e, ['done:' + e.id]);
    } while (Object.keys(keys).length + seen.size > before);
    return seen;
  }

  // Everything the player could do next. "fresh" marks things not seen before.
  function actions(story, game) {
    const c = game.current, keys = game.keys;
    if (c) {
      const { person, conv } = currentTalk(story, game);
      const topics = topicsFor(person, conv, keys).map(t => ({ fresh: !has(keys, talkKey('asked', person, conv, t)), run: () => ask(story, game, t.id) }));
      return [...topics, { fresh: topics.length === 0, run: () => leave(story, game) }];
    }
    const people = visiblePeople(story, keys).map(p => [p, conversationFor(p, keys)]).filter(([, c]) => c).map(([p, c]) => ({
      fresh: !has(keys, talkKey('open', p, c)) || topicsFor(p, c, keys).some(t => !has(keys, talkKey('asked', p, c, t))),
      run: () => talk(story, game, p.id),
    }));
    const events = activeEvents(story, keys).map(e => ({ fresh: !has(keys, 'done:' + e.id), run: () => startEvent(story, game, e.id) }));
    return [...people, ...events];
  }

  // Lets a random player play many games. Returns what was seen and how the games ended.
  function simulate(story, runs = 200, maxSteps = 600) {
    let seed = 1;
    const random = () => (seed = seed * 16807 % 2147483647) / 2147483647;
    const seen = {}, result = { runs, ended: 0, seen, steps: 0 };
    for (let r = 0; r < runs; r++) {
      const game = { keys: {}, trail: [], current: null, over: false };
      runAutos(story, game);
      for (let s = 0; s < maxSteps && !game.over; s++) {
        while (game.current?.queue.length) { game.current.queue = []; settle(story, game); }
        if (game.over) break;
        const all = actions(story, game), fresh = all.filter(a => a.fresh);
        if (!all.length || (!fresh.length && !game.current && s > 100)) break;
        const pick = fresh.length && random() < 0.85 ? fresh : all;
        pick[Math.floor(random() * pick.length)].run();
        result.steps++;
      }
      if (game.over) result.ended++;
      for (const k of new Set(game.trail.filter(t => t.on).map(t => t.key))) seen[k] = (seen[k] || 0) + 1;
    }
    return result;
  }

  // Finds mistakes in the story. Returns [{ level: 'error' | 'warning', text, where }]
  function check(story) {
    const found = [], report = (level, text, where) => found.push({ level, text, where });
    const given = new Set(), needed = new Set(), autos = new Set();
    for (const p of story.people) {
      autos.add('talked:' + p.id);
      for (const c of p.conversations) {
        ['open', 'had'].forEach(k => autos.add(talkKey(k, p, c)));
        c.topics.forEach(t => autos.add(talkKey('asked', p, c, t)));
      }
    }
    story.events.forEach(e => autos.add('done:' + e.id));
    eachKeyList(story, (o, f, kind) => o[f].forEach(k => (kind === 'gives' ? given : kind === 'needs' ? needed : new Set()).add(k)));
    eachKeyList(story, (o, f, kind, where) => o[f].forEach(k => {
      if (isAuto(k) && !autos.has(k)) report('error', `Bedingung verweist auf etwas, das es nicht mehr gibt: ${k}`, where);
      else if (kind === 'needs' && f !== 'none' && !isAuto(k) && !given.has(k)) report('error', `Schlüssel „${k}“ wird gebraucht, aber nirgends vergeben.`, where);
    }));
    for (const k of Object.keys(story.keys)) {
      if (given.has(k) && !needed.has(k)) report('warning', `Schlüssel „${k}“ wird vergeben, aber nirgends abgefragt.`, { key: k });
      if (!given.has(k) && !needed.has(k)) report('warning', `Schlüssel „${k}“ wird nicht benutzt.`, { key: k });
    }
    const ok = reachable(story);
    for (const p of story.people) {
      if (!ok.has(p.id)) { report('error', `${p.name} erscheint nie in der Spielwelt.`, { person: p.id }); continue; }
      if (!p.conversations.length) report('warning', `${p.name} hat noch kein Gespräch.`, { person: p.id });
      for (const c of p.conversations) {
        if (!ok.has(p.id + '/' + c.id)) { report('error', `${p.name}: Gespräch „${c.title}“ ist nie erreichbar.`, { person: p.id, conv: c.id }); continue; }
        if (!c.opening.length && !c.topics.length) report('warning', `${p.name}: Gespräch „${c.title}“ ist leer.`, { person: p.id, conv: c.id });
        for (const t of c.topics) {
          const where = { person: p.id, conv: c.id, topic: t.id };
          if (!ok.has(p.id + '/' + c.id + '/' + t.id)) report('error', `${p.name}: Auswahl „${t.label}“ erscheint nie.`, where);
          if (!t.lines.length) report('warning', `${p.name}: Auswahl „${t.label}“ hat noch keinen Text.`, where);
        }
      }
    }
    for (const e of story.events) {
      if (!ok.has('event:' + e.id)) report('error', `Ereignis „${e.name}“ ist nie erreichbar.`, { event: e.id });
      if (!e.lines.length) report('warning', `Ereignis „${e.name}“ hat noch keinen Text.`, { event: e.id });
    }
    return found.sort((a, b) => a.level.localeCompare(b.level));
  }

  return {
    holds, visiblePeople, conversationFor, topicsFor, activeEvents, talkKey, isAuto,
    newGame, talk, startEvent, next, settle, ask, leave, setKey, runAutos,
    slug, cond, strings, cleanStory, cleanPerson, cleanConversation, cleanEvent, uniqueIds,
    registerKeys, replaceKey, eachKeyList, reachable, simulate, check,
  };
})();

if (typeof module !== 'undefined') module.exports = Story;
