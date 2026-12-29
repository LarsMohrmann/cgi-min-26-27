// Simple background sounds, made from filtered noise and a few oscillators. No sound files needed.
const Sound = (() => {
  const names = { '': 'Kein Ton', sea: 'Meer', wind: 'Wind', rain: 'Regen', night: 'Grillen in der Nacht', fire: 'Kaminfeuer', tension: 'Anspannung' };
  let ctx = null, master = null, current = '', stopAll = null;

  function noise() {
    const buffer = ctx.createBuffer(1, ctx.sampleRate * 4, ctx.sampleRate), d = buffer.getChannelData(0);
    for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
    const s = ctx.createBufferSource();
    s.buffer = buffer;
    s.loop = true;
    return s;
  }

  // noise -> filter -> volume, the volume goes slowly up and down
  function layer(out, nodes, type, freq, q, volume, swing, rate) {
    const s = noise(), f = ctx.createBiquadFilter(), g = ctx.createGain(), lfo = ctx.createOscillator(), depth = ctx.createGain();
    f.type = type; f.frequency.value = freq; f.Q.value = q;
    g.gain.value = volume; lfo.frequency.value = rate; depth.gain.value = swing;
    lfo.connect(depth).connect(g.gain);
    s.connect(f).connect(g).connect(out);
    s.start(); lfo.start();
    nodes.push(s, lfo);
    return f;
  }

  function tone(out, nodes, type, freq, volume, rate, swing) {
    const o = ctx.createOscillator(), g = ctx.createGain(), lfo = ctx.createOscillator(), depth = ctx.createGain();
    o.type = type; o.frequency.value = freq; g.gain.value = volume;
    lfo.frequency.value = rate; depth.gain.value = swing;
    lfo.connect(depth).connect(g.gain);
    o.connect(g).connect(out);
    o.start(); lfo.start();
    nodes.push(o, lfo);
  }

  const build = {
    sea: (o, n) => { layer(o, n, 'lowpass', 500, 0.5, 0.25, 0.18, 0.11); layer(o, n, 'bandpass', 1800, 0.6, 0.05, 0.045, 0.13); },
    wind: (o, n) => { layer(o, n, 'bandpass', 420, 3, 0.35, 0.25, 0.09); layer(o, n, 'bandpass', 760, 6, 0.15, 0.13, 0.17); },
    rain: (o, n) => { layer(o, n, 'highpass', 2500, 0.3, 0.1, 0.02, 0.2); layer(o, n, 'lowpass', 300, 0.5, 0.08, 0.02, 0.1); },
    night: (o, n) => { tone(o, n, 'sine', 4300, 0.008, 14, 0.008); tone(o, n, 'sine', 3900, 0.005, 9, 0.005); layer(o, n, 'lowpass', 250, 0.5, 0.08, 0.03, 0.07); },
    fire: (o, n) => { layer(o, n, 'lowpass', 180, 0.7, 0.35, 0.1, 0.7); layer(o, n, 'bandpass', 2600, 2, 0.02, 0.02, 7.3); },
    tension: (o, n) => { tone(o, n, 'sawtooth', 55, 0.05, 0.1, 0.03); tone(o, n, 'sine', 58.3, 0.16, 0.13, 0.08); layer(o, n, 'bandpass', 200, 4, 0.15, 0.1, 0.06); },
  };

  function play(name) {
    if (name === current) return;
    stop();
    if (!build[name]) return;
    ctx ||= new AudioContext();
    ctx.resume();
    const nodes = [];
    master = ctx.createGain();
    master.gain.setValueAtTime(0, ctx.currentTime);
    master.gain.linearRampToValueAtTime(0.7, ctx.currentTime + 1.5);
    master.connect(ctx.destination);
    build[name](master, nodes);
    const out = master;
    stopAll = () => {
      out.gain.cancelScheduledValues(ctx.currentTime);
      out.gain.setTargetAtTime(0, ctx.currentTime, 0.3);
      setTimeout(() => { nodes.forEach(n => n.stop()); out.disconnect(); }, 1500);
    };
    current = name;
  }

  function stop() {
    stopAll?.();
    stopAll = null;
    current = '';
  }

  return { names, play, stop };
})();
