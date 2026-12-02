// Turns timeline.json (when each step appeared) and narration.json (caption texts) into subtitles.srt.
import fs from 'node:fs';
const captions = Object.fromEntries(JSON.parse(fs.readFileSync('narration.json', 'utf8')).map(c => [c.id, c.text]));
// Recorded videos run slightly longer than real time: scale the marks by video length / real length.
const scale = Number(process.argv[2] || 1);
const timeline = JSON.parse(fs.readFileSync('timeline.json', 'utf8')).map(e => ({ ...e, at: Math.round(e.at * scale) }));
const stamp = ms => {
  const h = Math.floor(ms / 3600000), m = Math.floor(ms / 60000) % 60, s = Math.floor(ms / 1000) % 60, x = ms % 1000;
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')},${String(x).padStart(3, '0')}`;
};
// Long captions are split in two lines near the middle.
const wrap = text => {
  if (text.length <= 60) return text;
  const middle = text.length / 2;
  let best = -1;
  for (let i = 0; i < text.length; i++) if (text[i] === ' ' && (best < 0 || Math.abs(i - middle) < Math.abs(best - middle))) best = i;
  return text.slice(0, best) + '\n' + text.slice(best + 1);
};
const blocks = [];
timeline.forEach((entry, i) => {
  if (!captions[entry.id]) return;
  const next = timeline[i + 1]?.at ?? entry.at + 5000;
  blocks.push(`${blocks.length + 1}\n${stamp(entry.at)} --> ${stamp(Math.max(entry.at + 1500, next - 150))}\n${wrap(captions[entry.id])}\n`);
});
fs.writeFileSync('subtitles.srt', blocks.join('\n'));
console.log(`${blocks.length} subtitles, video length ${Math.round(timeline.at(-1).at / 1000)} s`);
