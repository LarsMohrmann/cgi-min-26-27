// The AI author: builds the prompts, asks Claude and turns the answer into a list of proposals.
const AI = (() => {
  let sample = null;
  const init = async () => { sample = window.claude?.use ? await claude.use('sample') : null; return !!sample; };

  const RULES = `Du bist Autor für ein ruhiges, erzählerisches 3D-Spiel (Walking-Simulator). Der Spieler läuft herum, spricht mit Personen, betritt Orte und findet selten Gegenstände.
Der gesamte Fortschritt besteht aus Schlüsseln (einfache Merker, die der Spieler nie sieht).

SO FUNKTIONIERT DAS SPIEL
- Bedingung "when": {"all":[...],"any":[...],"none":[...]}: alle Schlüssel aus all, mindestens einer aus any, keiner aus none. Leere Listen gelten immer als erfüllt.
- Personen stehen nur in der Welt, wenn ihr "when" erfüllt ist. So wächst die Welt nach und nach.
- Eine Person hat mehrere Gespräche in einer Liste. Es läuft immer das ERSTE passende Gespräch. "once": true heißt: danach kommt es nicht wieder, und das nächste passende ist dran. So weiß die Person beim zweiten Mal, dass man sich kennt. Das letzte Gespräch einer Person soll once=false und möglichst keine Bedingung haben, damit sie immer etwas sagt.
- Ein Gespräch: "opening" (wer in der ersten Zeile steht, spricht zuerst), dann wählt der Spieler aus "topics". "closing" kommt beim Verabschieden. "again" ersetzt opening, wenn man dasselbe Gespräch noch einmal beginnt.
- "label" einer Auswahl beschreibt die Absicht und ist KEINE wörtliche Rede: "Nach dem Schlüssel fragen". Die wörtliche Rede steht in "lines".
- Nachfragen entstehen über Bedingungen: Auswahl B hat "all":["asked:PERSON/GESPRÄCH/AUSWAHL_A"] oder braucht einen Schlüssel, den A vergibt.
- "gives" vergibt Schlüssel, "removes" nimmt sie weg. "ends": true beendet das Gespräch nach dieser Auswahl.
- Automatische Schlüssel, die man in Bedingungen verwenden darf und nie selbst vergibt: talked:PERSON (Gespräch beendet), asked:PERSON/GESPRÄCH/AUSWAHL, done:EREIGNIS.
- Ereignisse: trigger "area" (Ort betreten), "item" (Gegenstand finden, selten), "auto" (startet von selbst, sobald die Bedingung erfüllt ist). style "cutscene" (Szene mit Bild, "setting" beschreibt das Bild) oder "thought" (die Spielfigur denkt nur). "ending": true beendet das Spiel.
- "who" in Zeilen: "npc" (die angesprochene Person), "player" (Spielfigur), "think" (Gedanke der Spielfigur), "narrator" (Erzähler) oder die id einer anderen Person. In Ereignissen gibt es kein "npc".
- "sound" eines Ereignisses: "", "sea", "wind", "rain", "night", "fire" oder "tension".

SO SCHREIBST DU
- Jede Person hat eine eigene Stimme, passend zu Beschreibung und Sprechweise. Kurze, gesprochene Sätze. Keine Erklärmonologe, keine Floskeln.
- Personen haben eigene Interessen, weichen aus, wissen nicht alles. Wichtiges ergibt sich aus Andeutungen.
- 2 bis 6 Zeilen pro Auswahl, 2 bis 5 Auswahlmöglichkeiten pro Gespräch. Nicht jede muss einen Schlüssel geben.
- Jeder Schlüssel, der gebraucht wird, muss vorher irgendwo erreichbar vergeben werden. Keine Kreise, keine Sackgassen.
- Widersprich nicht der vorhandenen Geschichte. Schreibe in der Sprache der Geschichte.

ANTWORTFORMAT: nur ein JSON-Objekt, nichts davor oder danach. Lass weg, was du nicht änderst.
{"summary":"ein bis drei Sätze, was du vorschlägst",
 "keys":{"neuer_schluessel":"was er bedeutet"},
 "people":[{"id":"kleinbuchstaben_ohne_umlaute","name":"","role":"","place":"","description":"","voice":"","when":{},
   "conversations":[{"id":"","title":"","when":{},"once":true,"opening":[{"who":"npc","text":""}],
     "topics":[{"id":"","label":"","when":{},"lines":[{"who":"player","text":""}],"gives":[],"removes":[],"once":true,"ends":false}],
     "again":[],"closing":[],"gives":[]}]}],
 "events":[{"id":"","name":"","trigger":"area","style":"cutscene","place":"","setting":"","sound":"","when":{},"lines":[],"gives":[],"removes":[],"repeat":false,"ending":false}]}
Vorhandenes änderst du, indem du dieselbe id verwendest. Bei einer vorhandenen Person gibst du nur die Felder an, die sich ändern, und nur die Gespräche, die neu oder geändert sind. Ein geändertes Gespräch oder Ereignis gibst du immer vollständig an.`;

  // The story as text for Claude: everything about structure, the spoken lines only for the parts in focus.
  function overview(story, focus = {}) {
    const strip = o => JSON.parse(JSON.stringify(o, (k, v) =>
      v === '' || v === false || k === 'picture' || (Array.isArray(v) && !v.length) || (v && typeof v === 'object' && !Array.isArray(v) && !Object.keys(v).length) ? undefined : v));
    const short = lines => lines.length ? lines.map(l => l.who + ': ' + l.text).join(' / ').slice(0, 160) : undefined;
    return JSON.stringify(strip({
      title: story.title, premise: story.premise, tone: story.tone, player: story.player, keys: story.keys,
      people: story.people.map(p => p.id === focus.person ? p : {
        ...p, conversations: p.conversations.map(c => ({ ...c, opening: short(c.opening), closing: undefined, again: undefined,
          topics: c.topics.map(t => ({ ...t, lines: short(t.lines) })) })),
      }),
      events: story.events.map(e => e.id === focus.event ? e : { ...e, lines: short(e.lines) }),
    }));
  }

  function prompt(story, task, focus, previous) {
    return `${RULES}

DIE BISHERIGE GESCHICHTE (gesprochener Text ist teils gekürzt)
${overview(story, focus)}

AUFGABE
${task}${previous ? `

DEIN LETZTER VORSCHLAG (noch nicht übernommen)
${JSON.stringify(previous.raw)}

ÄNDERUNGSWUNSCH DES AUTORS
${previous.wish}
Antworte wieder mit dem vollständigen, überarbeiteten Vorschlag.` : ''}`;
  }

  // Splits an answer into single proposals, which the author can switch on and off.
  function proposals(story, raw) {
    const items = [];
    for (const [k, note] of Object.entries(raw.keys || {})) {
      if (!Story.isAuto(k) && story.keys[k] !== String(note)) items.push({ kind: 'key', id: k, note: String(note), isNew: !(k in story.keys) });
    }
    for (const p of Array.isArray(raw.people) ? raw.people : []) {
      const clean = Story.cleanPerson(p), old = story.people.find(x => x.id === clean.id);
      const fields = ['name', 'role', 'place', 'description', 'voice', 'when'].filter(f => p[f] !== undefined && (!old || JSON.stringify(old[f]) !== JSON.stringify(clean[f])));
      if (!old && !clean.name) clean.name = clean.id;
      if (!old || fields.length) items.push({ kind: 'person', id: clean.id, name: clean.name || old?.name, isNew: !old, data: Object.fromEntries(fields.map(f => [f, clean[f]])) });
      for (const c of clean.conversations) {
        const before = old?.conversations.find(x => x.id === c.id);
        items.push({ kind: 'conv', id: c.id, person: clean.id, name: old?.name || clean.name, isNew: !before, data: c });
      }
    }
    for (const e of Array.isArray(raw.events) ? raw.events : []) {
      const clean = Story.cleanEvent(e), old = story.events.find(x => x.id === clean.id);
      if (!clean.name) clean.name = old?.name || clean.id;
      if (old) clean.picture = old.picture;
      items.push({ kind: 'event', id: clean.id, isNew: !old, data: clean });
    }
    items.forEach(i => { i.on = true; });
    return items;
  }

  function accept(story, items) {
    const put = (list, item, at) => { const n = list.findIndex(x => x.id === item.id); if (n >= 0) list[n] = item; else list.splice(at ?? list.length, 0, item); };
    for (const i of items.filter(i => i.on)) {
      if (i.kind === 'key') story.keys[i.id] = i.note;
      if (i.kind === 'person') {
        const old = story.people.find(p => p.id === i.id);
        if (old) Object.assign(old, i.data); else story.people.push(Story.cleanPerson({ id: i.id, name: i.name, ...i.data }));
      }
      if (i.kind === 'conv') {
        const person = story.people.find(p => p.id === i.person);
        if (!person) continue;       // the new person was not accepted
        // The first fitting conversation wins, so a new one goes before the unconditional one at the end.
        const last = person.conversations.at(-1);
        const open = last && !last.once && !['all', 'any', 'none'].some(f => last.when[f].length);
        const special = i.data.once || ['all', 'any', 'none'].some(f => i.data.when[f].length);
        put(person.conversations, i.data, open && special ? person.conversations.length - 1 : undefined);
      }
      if (i.kind === 'event') put(story.events, i.data);
    }
    Story.registerKeys(story);
  }

  const ask = (text, options) => sample.json(text, { cache: false, ...options });

  async function paint(story, event, wish, options) {
    const { text } = await sample(`Zeichne ein stimmungsvolles Szenenbild für ein ruhiges Erzählspiel als SVG.
Szene: ${event.setting || event.name}
Ort: ${event.place || 'unbekannt'}
Stimmung der Geschichte: ${story.tone}
${wish ? 'Wunsch des Autors: ' + wish : ''}
Vorgaben: viewBox="0 0 800 340", xmlns gesetzt, flächiger Stil mit wenigen großen, klaren Formen und Kurven, eine Lichtrichtung, drei bis fünf Tiefenebenen, ferne Ebenen blasser, weiche Verläufe für Himmel und Wasser. Menschen nur als kleine Silhouetten. Kein Text, keine Filter, keine Animation, keine externen Bilder, höchstens 120 Elemente.
Antworte nur mit dem SVG-Code.`, { cache: false, ...options });
    const svg = text.match(/<svg[\s\S]*<\/svg>/)?.[0];
    if (!svg || svg.length > 60000 || new DOMParser().parseFromString(svg, 'image/svg+xml').querySelector('parsererror')) throw { code: 'invalid_svg' };
    return svg;
  }

  const messages = {
    not_granted: 'Die Seite darf Claude nicht benutzen. Lade sie neu und erlaube es beim nächsten Versuch.',
    sampling_disabled: 'Claude ist für dieses Konto hier nicht verfügbar.',
    rate_limited: 'Dein Claude-Limit ist gerade erreicht, oder es laufen zu viele Anfragen. Versuch es später noch einmal.',
    session_expired: 'Du musst dich bei Claude neu anmelden.',
    prompt_too_large: 'Die Geschichte ist zu groß für eine einzelne Anfrage.',
    invalid_json: 'Die Antwort war unvollständig. Versuch es noch einmal oder bitte um weniger auf einmal.',
    invalid_svg: 'Das Bild war unvollständig. Versuch es noch einmal.',
    refused: 'Claude hat diese Anfrage abgelehnt. Formuliere den Wunsch anders.',
  };
  const message = e => messages[e?.code] || 'Die Anfrage hat nicht geklappt. Versuch es noch einmal.';

  return { init, prompt, ask, paint, proposals, accept, message, get available() { return !!sample; } };
})();
