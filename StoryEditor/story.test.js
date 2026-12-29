// Run with: node story.test.js
const assert = require('node:assert');
const Story = require('./story.js');
const load = () => Story.cleanStory(JSON.parse(require('node:fs').readFileSync(__dirname + '/example-story.json', 'utf8')));

// Reads all waiting lines, like a player who clicks "next".
const read = (s, g) => { while (g.current?.queue.length) { Story.next(s, g); Story.settle(s, g); } };
const names = (s, g) => Story.visiblePeople(s, g.keys).map(p => p.id).join();

// the example story from start to end
{
  const s = load(), g = Story.newGame(s);
  assert.equal(g.current.event, 'ankunft');
  read(s, g);
  assert.equal(names(s, g), 'wiebke,ole');
  Story.talk(s, g, 'wiebke'); read(s, g);
  assert.deepEqual(Story.topicsFor(s.people[0], s.people[0].conversations[0], g.keys).map(t => t.id), ['leuchtturm', 'wetter']);
  Story.leave(s, g); read(s, g);
  // left too early: the conversation is still there and starts with the "again" lines
  Story.talk(s, g, 'wiebke');
  assert.equal(g.current.conv, 'ankunft');
  assert.equal(g.current.queue[0].text, 'Noch was?');
  read(s, g);
  Story.ask(s, g, 'leuchtturm'); read(s, g);
  assert(g.keys.weiss_dunkel);
  Story.leave(s, g); read(s, g);
  Story.talk(s, g, 'wiebke');
  assert.equal(g.current.conv, 'spaeter');
  read(s, g); Story.leave(s, g); read(s, g);
  Story.talk(s, g, 'ole'); read(s, g);
  Story.ask(s, g, 'henning'); read(s, g); Story.ask(s, g, 'streit'); read(s, g); Story.leave(s, g); read(s, g);
  assert.equal(names(s, g), 'wiebke,ole,grete');
  Story.startEvent(s, g, 'strand'); read(s, g);
  Story.talk(s, g, 'grete'); read(s, g); Story.ask(s, g, 'woher'); read(s, g); Story.leave(s, g); read(s, g);
  assert.deepEqual(Story.activeEvents(s, g.keys).map(e => e.id), ['logbuch']);
  Story.startEvent(s, g, 'logbuch'); read(s, g);
  Story.talk(s, g, 'mats'); read(s, g); Story.ask(s, g, 'suppe'); read(s, g); Story.leave(s, g); read(s, g);
  Story.startEvent(s, g, 'bootshaus'); read(s, g);
  Story.talk(s, g, 'henning'); read(s, g); Story.ask(s, g, 'licht'); read(s, g); Story.ask(s, g, 'seite'); read(s, g);
  assert(g.over);
}

// the checker: the example has no errors, a random player always finds the end
{
  const s = load();
  console.log(Story.check(s).map(f => f.level + ': ' + f.text).join('\n') || 'no findings');
  assert(!Story.check(s).some(f => f.level === 'error'));
  const r = Story.simulate(s);
  console.log(`ended ${r.ended}/${r.runs}, ${Math.round(r.steps / r.runs)} steps per game`);
  assert.equal(r.ended, r.runs);

  Story.replaceKey(s, 'hat_schluessel', 'besitzt_schluessel');
  assert(!JSON.stringify(s).includes('hat_schluessel'));
  s.events.find(e => e.id === 'strand').gives = [];
  assert(Story.check(s).some(f => f.level === 'error' && f.text.includes('besitzt_schluessel')));
  assert.equal(Story.simulate(s, 20).ended, 0);
}

// broken input is repaired
{
  const s = Story.cleanStory({ people: [{ name: 'Jürgen Groß' }, { name: 'Jürgen Groß', conversations: [{ topics: [{ label: 'A', gives: 'x' }] }] }], events: [{ trigger: '?', when: { all: ['neu'] } }] });
  assert.deepEqual(s.people.map(p => p.id), ['juergen_gross', 'juergen_gross_2']);
  assert.equal(s.events[0].trigger, 'area');
  assert('neu' in s.keys);
}
console.log('ok');
