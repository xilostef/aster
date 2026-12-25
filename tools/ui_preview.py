"""Builds dist/preview.html: the real interface with a stub host, for design review in a browser.

Open dist/preview.html#home, #listening, #running, #done, #review, #settings, #compact, #error.
"""
from pathlib import Path

root = Path(__file__).resolve().parent.parent
src = root / "src"
html = (src / "Index.html").read_text(encoding="utf-8")
stub = r"""
<script>
const sent = [];
let listener;
window.chrome = { webview: {
  postMessage(m) { sent.push(m); if (m.action === 'settings') later('openSettings'); if (m.action === 'usage') later('usage', usage); },
  addEventListener(t, fn) { listener = fn; }
}};
function fire(type, data) { listener && listener({ data: { type, data } }); }
function later(type, data, ms = 30) { setTimeout(() => fire(type, data), ms); }
const usage = { app: '212 MB', cpu: '3.4 s CPU since start', server: '1,204 MB RAM', model: 'Loaded · sleeps after 5 idle min',
  gpu: '19,712 / 24,564 MB VRAM · 3% load', voice: 'Hey Jarvis (openWakeWord) · Whisper large-v3-turbo, loaded',
  latency: '2.31 s model · 2.92 s per step (14 steps)', logs: 'C:\\Aster\\logs' };
const demoSettings = { prefs: { strict: false, jarvis: false, dock: true, talk: true, wake: true, pin: false, vision: true, reduce: false, tray: true, stay: true, updates: true, memory: true,
  idle: 5, sensitivity: 'normal', voice: 'en-GB · Northern English male  /  Piper', mic: 'Microphone (Chat-Audeze Maxwell)' },
  memories: ['my project folder is D:\\Work', 'I write my English essays in Word'],
  saved: ['Open Calculator and calculate 17 times 26.', 'Summarize the visible page in three bullets.'],
  voices: ['en-GB · Northern English male  /  Piper', 'en-US · Microsoft David'], mics: ['Windows default', 'Microphone (Chat-Audeze Maxwell)', 'CABLE Output (VB-Audio Virtual)'],
  endpoint: 'http://127.0.0.1:18647/v1/chat/completions', model: 'Qwen4-35B-A3B', hasKey: false, local: true, mode: 'Qwen4 35B', managed: true,
  localUrl: 'http://127.0.0.1:18647/v1/chat/completions', localId: 'Qwen4-35B-A3B', startup: false, modernVoice: true, whisper: true,
  engine: 'Hey Jarvis (openWakeWord) · Whisper large-v3-turbo', version: '1.2 · 2026.12.23', number: '1.2' };
const demoUpdate = { state: 'available', version: '1.3', current: '1.2', percent: 0, text: '', notes: 'New in 1.3\n• First new thing\n• Second new thing' };
window.addEventListener('load', () => {
  fire('settings', demoSettings); fire('status', { text: 'Ready', busy: false, paused: false }); fire('ear', 'Say “Hey Aster” to begin');
  window.scene(location.hash.slice(1) || 'home');
});
document.addEventListener('scene', () => window.scene(document.body.dataset.scene));
window.scene = scene => {
  const plan = ['Open the browser address bar', 'Go to the weather site', 'Read tomorrow\'s forecast', 'Report the high temperature'];
  if (scene === 'listening') { fire('begin', null); fire('status', { text: 'Listening…', busy: true }); fire('ear', 'Listening…'); fire('listening', true);
    let t = 0; setInterval(() => fire('level', Math.abs(Math.sin(t += .4)) * .7), 80); }
  if (['running', 'done', 'review', 'compact', 'admin', 'command'].includes(scene)) {
    fire('begin', 'Check tomorrow\'s weather in Leeds and tell me the high'); fire('log', { label: 'You', msg: 'Check tomorrow\'s weather in Leeds and tell me the high' });
    fire('plan', { steps: plan, done: 0 }); fire('log', { label: 'Plan', msg: plan.map((p, i) => (i + 1) + '. ' + p).join('\n') });
    fire('status', { text: 'Thinking', busy: true }); fire('progress', { observations: 4, actions: 3, compactions: 0 });
    fire('log', { label: 'Executed', msg: 'Address and search bar   ·   KEY   address bar' });
    fire('log', { label: 'Executed', msg: 'Typed “weather leeds tomorrow” into “Address and search bar”' });
    fire('log', { label: 'No change', msg: 'The screen did not visibly change. Aster will try another way.' });
    fire('plan', { steps: plan, done: 2 }); fire('thought', 'The forecast card is visible; reading the high for tomorrow');
  }
  if (scene === 'done') { fire('log', { label: 'Aster', msg: 'Tomorrow in Leeds: high of 9°C, light rain in the afternoon.' }); fire('plan', { steps: plan, done: 4 }); fire('finish', 'Completed'); }
  if (scene === 'command') { fire('log', { label: 'Ran', msg: 'Get-Volume -DriveLetter C' }); fire('log', { label: 'Output', msg: 'DriveLetter SizeRemaining\n----------- -------------\n          C  915954999296' }); fire('review', { id: 3, proposal: 'x', detail: '', image: null, heading: 'Review command', approve: 'Run command', hint: 'Read the whole command. It runs once, and Aster cannot undo what it changes.', action: 'Run this PowerShell command?', rows: [['Command','New-Item -ItemType Directory -Path "$env:USERPROFILE\\Desktop\\AsterTest"'],['Why ask','“New-Item” is not on the read-only list.'],['Runs as','You, without administrator rights']] }); }
  if (scene === 'admin') fire('review', { id: 2, proposal: 'Restart Aster as administrator', detail: '', image: null, heading: 'Administrator window', approve: 'Restart as administrator', hint: 'Aster stays elevated until you quit it. Approval checks still apply to every action.', action: 'Restart as administrator to control “Task Manager”', rows: [['Window','Task Manager'],['Why','This window runs as administrator. Windows only accepts clicks and keys from apps that also run as administrator.'],['Then','Aster restarts, Windows asks for permission, and this task continues where it left off.']] });
  if (scene === 'review') fire('review', { id: 1, proposal: 'CLICK   (1630, 912)  Delete', detail: 'Foreground  ·  Inbox - Mail\nControl  ·  Delete  (Button)\nDialog  ·  Delete this conversation? · Delete · Cancel\nRemoves the selected email thread\nCheck the target and any consequences before allowing this input.', image: null, action: 'Click “Delete”', rows: [['Window','Inbox - Mail'],['Control','Delete · Button'],['Dialog','Delete this conversation? · Delete · Cancel'],['Model\'s reason','Removes the selected email thread'],['Model\'s risk','consequential'],['Input','CLICK   (1630, 912)']] });
  if (scene === 'update') { fire('update', demoUpdate); document.getElementById('version').click(); }
  if (scene === 'updaterow') { fire('update', demoUpdate); document.getElementById('version'); document.querySelector('[data-cmd=settings]').click(); setTimeout(() => drawSettings(3), 200); }
  if (scene === 'finished') { fire('compact', true); fire('begin', 'open Paint and draw a house'); fire('log', { label: 'Opened', msg: 'Paint' }); fire('log', { label: 'Executed', msg: 'house   ·   DRAW   5 shapes' }); fire('log', { label: 'Aster', msg: 'Paint is open and a house with a roof, two windows and a door has been drawn.' }); fire('finish', 'Completed'); }
  if (scene === 'memory') { document.querySelector('[data-cmd=settings]').click(); setTimeout(() => drawSettings(4), 200); }
  if (scene === 'settings') { document.querySelector('[data-cmd=settings]').click(); }
  if (scene.startsWith('setup')) {
    const base = { state: 'choose', model: 'Qwen4 35B', folder: 'C:\\Users\\you\\AppData\\Local\\Aster Models', need: 31.9e9, free: 412e9, total: 31.9e9, done: 0, part: '', speed: 0, left: -1, error: '', checking: false, card: 'NVIDIA GeForce RTX 4090, 24 GB', cardProblem: '', folderProblem: '' };
    fire('settings', { ...demoSettings, local: false, mode: 'Windows', managed: false, prefs: { ...demoSettings.prefs, vision: false } });
    fire('setup', { ...base, ...({ 'setup-loading': { state: 'loading', done: 7.42e9, need: 12.5e9, part: 'AI model', speed: 38e6, left: 331 }, 'setup-error': { state: 'error', done: 7.42e9, need: 12.5e9, error: 'The disk is full. This drive needs 14 GB more free space. Choose another folder or make room.', folderProblem: 'This drive needs 14 GB more free space.' },
      'setup-nocard': { card: 'NVIDIA GeForce GTX 1650, 4 GB', cardProblem: 'Screen tasks need an NVIDIA card with at least 8 GB of memory. This one has 4 GB.' }, 'setup-paused': { state: 'paused', done: 7.42e9, need: 12.5e9 }, 'setup-checking': { state: 'checking', done: 19.98e9 }, 'setup-ready': { state: 'ready', done: 19.98e9, need: 0 } }[scene] || {}) });
  }
  if (scene === 'compact' || scene === 'narrow') fire('compact', scene === 'compact');
  if (scene === 'error') { fire('error', 'Vision server unreachable. Connection refused.'); }
};
</script>
"""
css = (src / "Design.css").read_text(encoding="utf-8")
js = (src / "Client.js").read_text(encoding="utf-8")
page = html.replace("/*APP_CSS*/", css).replace("<script>/*APP_JS*/</script>", stub + "<script>" + js + "</script>")
page = page.replace("default-src 'none'", "default-src 'self'")
out = root / "dist"
out.mkdir(exist_ok=True)
for scene in ["home", "listening", "running", "done", "review", "settings", "memory", "compact", "error", "narrow", "admin", "command", "update", "updaterow", "setup", "setup-loading", "setup-paused", "setup-error", "setup-nocard", "setup-checking", "setup-ready", "finished"]:
    (out / ("preview-" + scene + ".html")).write_text(page.replace("location.hash.slice(1) || 'home'", repr(scene)),
                                                      encoding="utf-8")
print(out)
