'use strict';
const $ = id => document.getElementById(id);
const host = window.chrome.webview;
const send = (action, data = {}) => host.postMessage({action, ...data});
const paths = {
    pin : 'M14 3l7 7-3 1-4 4-1 5-9-9 5-1 4-4zM9 15l-6 6',
    bar : 'M4 4h16a1 1 0 0 1 1 1v14a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V5a1 1 0 0 1 1-1ZM8 15.5h8',
    min : 'M5 12h14',
    max : 'M5 5h14v14H5z',
    x : 'M5 5l14 14M19 5 5 19',
    down : 'M5 9l7 7 7-7',
    new : 'M12 4H6a3 3 0 0 0-3 3v11a3 3 0 0 0 3 3h11a3 3 0 0 0 3-3v-6M18 3l3 3-10 10-4 1 1-4z',
    history : 'M3 5v5h5M3.7 10a8.6 8.6 0 1 1 .7 6M12 7v5l3 2',
    star : 'M12 3l2.9 5.9 6.5.95-4.7 4.6 1.1 6.45-5.8-3.05L6.2 20.9l1.1-6.45-4.7-4.6 6.5-.95Z',
    keys :
        'M4 5h16q2 0 2 2v10q0 2-2 2H4q-2 0-2-2V7q0-2 2-2ZM6 9h.1M10 9h.1M14 9h.1M18 9h.1M6 12h.1M10 12h.1M14 12h.1M18 12h.1M8 15.4h8',
    settings :
        'M10 2h4l.6 2.5 2 .9 2.3-1.1 2.5 3.4-1.7 2 .2 2.5 2 1.7-1.6 3.9-2.7-.3-1.9 1.6-.2 2.5H9l-.5-2.5-2-1.5-2.6.4-1.8-4 2.1-1.8.2-2.5-1.6-2.1 2.5-3.3 2.4 1.1 1.9-.9ZM15.5 12a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0',
    mic : 'M9 5a3 3 0 0 1 6 0v7a3 3 0 0 1-6 0ZM5 10v2a7 7 0 0 0 14 0v-2M12 19v3',
    monitor : 'M5 4h14q2 0 2 2v9q0 2-2 2H5q-2 0-2-2V6q0-2 2-2ZM12 17v3m-4 0h8',
    send : 'M21.4 3.4 15 20.1q-.5 1.2-1.2.1l-3.2-6.7-6.9-3.2q-1.2-.6.1-1.2L20.4 2.6q1.5-.6 1 .8Z M10.6 13.5l6.2-6.2',
    cursor : 'M5 3l14.5 8-6.3 1.9L10 19.2Z',
    scan :
        'M3 9V5a2 2 0 0 1 2-2h4m6 0h4a2 2 0 0 1 2 2v4m0 6v4a2 2 0 0 1-2 2h-4m-6 0H5a2 2 0 0 1-2-2v-4m4-6h10M7 12h10M7 15h6',
    grid : 'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
    spark : 'M10 4q0 8 8 8-8 0-8 9 0-9-8-9 8 0 8-8ZM19 2v6m-3-3h6',
    stop : 'M6 5h12q1 0 1 1v12q0 1-1 1H6q-1 0-1-1V6q0-1 1-1Z',
    pause : 'M8 5v14m8-14v14',
    play : 'M6 4l13 8-13 8Z',
    check : 'M4 12l5 5L20 6',
    edit : 'M17 3l4 4-13 13-5 1 1-5zM14 6l4 4',
    copy : 'M10 9h9q2 0 2 2v8q0 2-2 2h-9q-2 0-2-2v-8q0-2 2-2ZM4 15H3V5q0-2 2-2h9v2',
    info : 'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0ZM12 11v5M12 7.5v.2',
    refresh : 'M3 5v5h5m-5 0a9 9 0 0 1 16-4M21 19v-5h-5m5 0a9 9 0 0 1-16 4',
    trash : 'M4 6h16m-11 0V3h6v3m-9 0 1 15h10l1-15M10 10v7m4-7v7',
    pointer : 'M4 3l6 18 3-7 7-3z',
    list : 'M9 6h11M9 12h11M9 18h11M4 6h.01M4 12h.01M4 18h.01',
    chip : 'M7 7h10v10H7zM10 2v3m4-3v3M10 19v3m4-3v3M2 10h3m-3 4h3M19 10h3m-3 4h3',
    alert : 'M12 3 2 20h20ZM12 10v4M12 17v.2',
    terminal : 'M4 5h16v14H4ZM7 9l3 3-3 3M12 15h5',
    shield : 'M12 3 4 6v6c0 5 3.4 8.3 8 9 4.6-.7 8-4 8-9V6ZM9 12l2 2 4-4',
    folder : 'M3 7q0-2 2-2h4l2 2h8q2 0 2 2v8q0 2-2 2H5q-2 0-2-2Z',
    power : 'M12 3v8M7 6.3a8 8 0 1 0 10 0'
};
function icon(el, name)
{
    const ns = 'http://www.w3.org/2000/svg', svg = document.createElementNS(ns, 'svg'),
          p = document.createElementNS(ns, 'path');
    svg.setAttribute('viewBox', '0 0 24 24');
    svg.setAttribute('width', 18);
    svg.setAttribute('height', 18);
    svg.setAttribute('fill', name === 'stop' ? 'currentColor' : 'none');
    svg.setAttribute('stroke', 'currentColor');
    svg.setAttribute('stroke-width', name === 'send' ? 1.85 : 1.65);
    svg.setAttribute('stroke-linecap', 'round');
    svg.setAttribute('stroke-linejoin', 'round');
    p.setAttribute('d', paths[name]);
    svg.append(p);
    el.replaceChildren(svg);
    el.dataset.icon = name;
    return el;
}
function node(tag, cls = '', value = '')
{
    let el = document.createElement(tag);
    el.className = cls;
    el.textContent = value;
    return el
}
const glyph = name => icon(node('i'), name);
function button(text, fn, cls = 'secondary', symbol)
{
    const b = node('button', cls, text);
    b.onclick = fn;
    if (symbol)
        b.prepend(glyph(symbol));
    return b
}
function tool(symbol, label, fn)
{
    let el = button('', fn, 'tool', symbol);
    el.title = label;
    el.setAttribute('aria-label', label);
    return el
}
document.querySelectorAll('[data-icon]').forEach(el => icon(el, el.dataset.icon));
for (let i = 0; i < 10; i++)
{
    const p = document.createElementNS('http://www.w3.org/2000/svg', 'path');
    p.setAttribute('d', 'M15 13 Q9 6 14 1 Q17 0 18 2 Q14 7 18 12Z');
    p.setAttribute('transform', 'rotate(' + i * 36 + ' 16 16)');
    p.setAttribute('fill', 'hsl(' + (248 + i * 4) + ' 95% ' + (74 + i * 1.45) + '%)');
    $('logo').append(p)
}
let settings, draft, current, running = false, paused = false, why = '', modal = '', reviewId, saved = [], tasks = [], timer,
                              returnFocus, lastState = 'Ready';
let setup = {state : 'hidden'};
let screenOnly = false, showMe = false, speech = false, ear = 'Wake word', heard = '', plan = null, thought = '', listening = false, warmed = 0, usageTimer, update = null;
const input = $('input'), panel = $('panel'), popup = $('popup'), foot = $('dialogFoot');
function toast(text, kind = 'info', stay = false)
{
    clearTimeout(timer);
    const n = $('notice');
    n.replaceChildren(glyph(kind === 'error' ? 'alert' : kind === 'ok' ? 'check' : 'info'), node('span', '', text));
    n.className = kind;
    n.hidden = false;
    n.classList.remove('leave');
    timer = setTimeout(() => {
        n.classList.add('leave');
        timer = setTimeout(() => n.hidden = true, 220)
    }, stay ? 60000 : kind === 'error' ? 7000 : 3800)
}
function sync()
{
    const active = running || speech;
    $('active').hidden = !active;
    document.body.classList.toggle('running', !!running);
    $('pause').hidden = !running || lastState.startsWith('Listening');
    $('listen').hidden = running && !paused;
    $('run').disabled = !input.value.trim();
    $('examples').hidden = !!current || running;
    // A task that needs the model leads to setup, which then shows the answer.
    const settingUp = setup.state !== 'hidden' && !running && (!current || current.outcome === 'Needs setup');
    $('home').hidden = !!current || running || settingUp;
    $('conversation').hidden = !current || settingUp;
    $('setup').hidden = !settingUp;
    if (settingUp)
    {
        $('examples').hidden = true;
        drawSetup()
    }
    $('state').textContent = paused && !listening ? (why ? 'Paused. ' + why : 'Paused')
                             : running ? lastState
                             : speech  ? 'Speaking'
                                       : current?.answer || current?.outcome || 'Ready';
    $('state').title = $('state').textContent;
    $('speaking').hidden = !speech || running;
    $('bookmark').classList.toggle('on', saved.includes(current?.goal));
    $('starDraft').hidden = !input.value.trim();
    $('starDraft').classList.toggle('on', saved.includes(input.value.trim()));
    $('modeLabel').textContent = screenOnly               ? 'View only'
                                 : showMe                 ? 'Show me'
                                 : settings?.prefs.strict ? 'Review each step'
                                                          : 'Computer control';
    $('input').placeholder = paused       ? 'Type “go on”, or something new…'
                             : running    ? 'Redirect this task…'
                             : screenOnly ? 'Ask about your screen…'
                             : showMe     ? 'What should Aster show you?'
                                          : 'Ask Aster to do something…';
    $('pause').title = paused ? 'Resume task' : 'Pause task';
    $('pause').setAttribute('aria-label', $('pause').title);
    icon($('pause'), paused ? 'play' : 'pause');
    document.body.classList.toggle('paused', !!paused);
    if (settings)
    {
        $('modelName').textContent = settings.mode;
        $('engine').title = settings.managed ? 'Local model · ' + settings.mode : settings.mode;
        $('engine').classList.toggle('external', !settings.managed);
        $('pin').classList.toggle('on', settings.prefs.pin);
        $('wake').setAttribute('aria-checked', settings.prefs.wake);
        $('jarvis').setAttribute('aria-checked', !!settings.prefs.jarvis);
        $('greeting').textContent = settings.prefs.jarvis ? 'At your service, sir' : 'How can I help?';
        document.body.classList.toggle('reduce', settings.prefs.reduce);
    }
    $('thought').textContent = running && !paused && !listening ? thought : '';
    $('thought').hidden = !$('thought').textContent;
    $('meter').hidden = !listening;
    $('hearing').hidden = !listening || !current || current.events.some(e => e.label !== 'You');
    document.body.classList.toggle('listening', listening);
    const phrase = settings?.prefs.jarvis ? '“Jarvis”' : '“Hey Aster”';
    if (settings)
    {
        $('prompt').textContent = !settings.prefs.vision && !settings.local
                                      ? 'Screen tasks are off · local commands still work'
                                  : settings.prefs.wake ? 'Say ' + phrase + ' or type a task below'
                                                        : 'Press F9 to speak or type a task below';
    }
    drawVersion();
    document.querySelectorAll('nav .nav').forEach(b => b.classList.toggle('on', !!modal && b.dataset.cmd === modal));
    drawPlan();
    $('activity').textContent = current?.outcome || 'Current task';
    $('taskTitle').textContent = current?.goal || 'Listening…';
    $('taskTitle').title = current?.goal || '';
}
const size = bytes => bytes >= 1e9 ? (bytes / 1e9).toFixed(1) + ' GB' : Math.round(bytes / 1e6) + ' MB';
function minutes(seconds)
{
    if (seconds < 0)
        return '';
    if (seconds < 60)
        return 'less than a minute left';
    const m = Math.round(seconds / 60);
    return m < 60 ? 'about ' + m + (m === 1 ? ' minute left' : ' minutes left') : 'about ' + Math.floor(m / 60) + ' h ' + m % 60 + ' min left';
}
function drawSetup()
{
    const d = setup, state = d.state;
    if (state === 'hidden')
        return;
    const loading = state === 'loading', checking = state === 'checking', ready = state === 'ready', started = state === 'paused' || state === 'error';
    const trouble = state === 'error' ? d.error : ready || loading || checking ? '' : d.cardProblem || d.folderProblem;
    // Missing disk space does not lock the button: a click checks again.
    const blocked = !!(d.cardProblem || d.checking);
    $('setupTitle').textContent = ready      ? 'Aster is ready'
                                  : loading  ? (d.outdated ? 'Getting the new AI model' : 'Setting up Aster')
                                  : checking ? 'Starting the AI model'
                                  : started  ? (state === 'error' ? 'Setup stopped' : 'Setup is paused')
                                  : d.outdated ? 'A better AI model is available'
                                             : 'Welcome to Aster';
    $('setupText').textContent = ready && d.old ? 'The old AI model is no longer needed. Deleting it for good frees ' + size(d.old) + '.'
                                 : ready    ? 'It runs on this PC. Try a first task and watch it work. F8 stops it at any time.'
                                 : loading  ? (d.outdated ? 'You can go on using Aster with the current model. ' : '') + 'You can close this window. The download goes on in the tray.'
                                 : checking ? 'This takes up to a minute.'
                                 : started  ? 'Everything downloaded so far is kept.' + (d.outdated ? ' The current model keeps working.' : '')
                                 : d.outdated ? 'It is faster and finds more on your screen. The current one keeps working until the new one has started.'
                                            : 'One download, and Aster can see your screen and work for you.';
    if (current && !ready)
        $('setupText').textContent = current.answer || $('setupText').textContent;
    const facts = $('setupFacts');
    facts.replaceChildren();
    facts.hidden = ready || loading || checking;
    const fact = (label, value, control) => {
        const line = node('div', 'stat');
        line.append(node('span', '', label), node('b', '', value));
        if (control)
            line.append(control);
        facts.append(line)
    };
    if (!facts.hidden)
    {
        fact('Graphics card', d.checking ? 'Checking…' : d.card || 'Not found');
        fact('Memory (RAM)', d.ram);
        fact('AI model', d.model);
        if (d.pace)
            fact('Speed', d.pace);
        fact('Download', d.need ? size(d.need) + (d.done ? ' left' : '') : 'Nothing left to download');
        const change = button('Change', () => send('setupFolder'));
        change.setAttribute('aria-label', 'Change the folder');
        fact('Save to', d.folder, change);
    }
    const share = d.total ? Math.min(100, d.done / d.total * 100) : 0;
    $('setupProgress').hidden = !(loading || (started && d.done));
    $('setupBar').firstChild.style.width = share + '%';
    $('setupBar').setAttribute('aria-valuenow', Math.floor(share));
    $('setupPart').textContent = size(d.done || 0) + ' of ' + size(d.total || 0) + (loading && d.part ? '  ·  ' + d.part : '');
    $('setupLeft').textContent = loading && d.speed ? size(d.speed) + '/s  ·  ' + minutes(d.left) : '';
    $('setupTrouble').textContent = trouble;
    $('setupTrouble').hidden = !trouble;
    document.querySelector('.setupCard').hidden = ready || checking;
    const actions = [];
    const main = (text, action) => {
        const b = button(text, () => {
            // The question that led here is answered.
            current = null;
            send(action)
        }, 'primary');
        b.disabled = !ready && blocked;
        actions.push(b)
    };
    if (ready && d.old)
        main('Delete the old model', 'setupDelete'), actions.push(button('Keep it', () => send('setupKeep')));
    else if (ready)
        main('Draw a house in Paint', 'setupFirst'), actions.push(button('Not now', () => send('setupClose')));
    else if (loading)
        actions.push(button('Pause', () => send('setupPause')));
    else if (!checking)
    {
        main(started ? 'Continue' : d.outdated ? 'Get the new model' : 'Set up Aster', 'setupStart');
        if (d.cardProblem)
            actions.push(button('Check again', () => send('setupCard')));
        if (!started)
            actions.push(button('I already have the model', () => send('setupFolder')));
        actions.push(button('Not now', () => send('setupClose')));
    }
    // Progress arrives four times a second. The buttons stay in place, so that a click or the keyboard focus is not lost.
    const shown = actions.map(b => b.textContent + b.disabled).join();
    if ($('setupActions').dataset.shown !== shown)
    {
        $('setupActions').dataset.shown = shown;
        $('setupActions').replaceChildren(...actions)
    }
    $('setupHint').textContent = ready || checking ? ''
                                                   : 'Parts come from GitHub, Hugging Face, PyPI and python.org. No account is needed. ' +
                                                     'Timers, sums and opening apps already work below.';
}
// The version is always visible. It turns into an update button when GitHub has a newer release.
function drawVersion()
{
    const b = $('version'), ready = update && [ 'available', 'downloading', 'installing' ].includes(update.state);
    b.textContent = !ready                         ? 'v' + (settings?.number || update?.current || '')
                    : update.state === 'available' ? 'Update to ' + update.version
                    : update.state === 'installing' ? 'Restarting…'
                                                   : 'Downloading ' + update.percent + '%';
    b.classList.toggle('ready', !!ready);
    b.title = ready ? 'Aster ' + update.version + ' is available' : 'Aster ' + (settings?.version || '');
}
function updateRow()
{
    const u = update || {}, busy = [ 'checking', 'downloading', 'installing' ].includes(u.state);
    const hint = u.state === 'checking'      ? 'Checking GitHub…'
                 : u.state === 'latest'      ? 'This is the latest version.'
                 : u.state === 'available'   ? 'Version ' + u.version + ' is available.'
                 : u.state === 'downloading' ? 'Downloading ' + u.version + ' · ' + u.percent + '%'
                 : u.state === 'installing'  ? 'Closing to install. Aster opens again by itself.'
                 : u.state === 'error'       ? u.text
                                             : 'Updates come from github.com/xilostef/aster.';
    const act = u.version ? button('Update and restart', () => send('installUpdate'), 'primary', 'check')
                          : button('Check for updates', () => send('checkUpdate'), 'secondary', 'refresh');
    act.disabled = busy;
    const line = row('Aster ' + (settings?.number || ''), hint, act);
    line.id = 'updateRow';
    return line
}
function showUpdate()
{
    showDialog('update', 'Aster ' + update.version + ' is available');
    panel.append(node('p', 'hint', 'You have ' + update.current + '. Aster downloads the new version, closes, updates and opens again. Your settings and models are kept.'),
                 node('div', 'content notes', update.notes || 'No release notes.'));
    foot.append(button('Later', dismiss), button('Update and restart', () => {
                    send('installUpdate');
                    closeDialog()
                }, 'primary', 'check'));
}
function drawPlan()
{
    const box = $('plan');
    const steps = plan?.steps || [];
    box.hidden = !current || steps.length < 2;
    if (box.hidden)
        return;
    const done = Math.min(plan.done || 0, steps.length), finished = current?.outcome === 'Completed';
    const key = steps.join('|') + done + finished + running;
    if (box.dataset.key === key)
        return;
    box.dataset.key = key;
    const head = node('div', 'planHead');
    head.append(glyph('list'), node('span', '', 'Plan'), node('div', 'space'),
                node('span', 'planCount', (finished ? steps.length : done) + ' of ' + steps.length));
    const bar = node('div', 'planBar'), fill = node('i');
    fill.style.width = (100 * (finished ? steps.length : done) / steps.length) + '%';
    bar.append(fill);
    const items = node('ol', 'planList');
    steps.forEach((text, i) => {
        const state = finished || i < done ? 'done' : i === done && running ? 'now' : '';
        const li = node('li', state);
        li.append(node('i', 'mark'), node('span', '', text));
        items.append(li)
    });
    box.replaceChildren(head, bar, items)
}
function sizeInput()
{
    if (input.value.trim() && !running && !screenOnly && Date.now() - warmed > 60000)
    {
        warmed = Date.now();
        send('warm')
    }
    input.style.height = 'auto';
    input.style.height = input.scrollHeight + 'px';
    sync()
}
function fill(value)
{
    closeDialog();
    input.value = value;
    sizeInput();
    input.focus();
    input.setSelectionRange(value.length, value.length)
}
function start(text, viewOnly = screenOnly)
{
    if (!text.trim())
        return;
    send(viewOnly ? 'inspect' : 'run', {text : text.trim()});
    input.value = '';
    sizeInput()
}
function entry({label, msg, time})
{
    const answer = label === 'Aster',
          warn = [ 'Stopped', 'Needs approval', 'Skipped', 'Audio', 'Microphone', 'Blocked', 'Rejected', 'No change',
                   'Wake unavailable', 'Voice' ].includes(label);
    const row = node('div', 'event' + (answer ? ' answer' : warn ? ' warn' : '') + (label === 'Stopped' ? ' bad' : ''));
    const badge = glyph(answer          ? 'spark'
                        : warn          ? 'info'
                        : label === 'Executed' ? 'pointer'
                        : label === 'Ran' || label === 'Output' ? 'terminal'
                        : label === 'Plan'     ? 'list'
                        : label === 'Model ready' ? 'chip'
                                               : 'check');
    badge.className = 'badge';
    const body = node('div', 'space'), head = node('div', 'entryLabel', label);
    head.append(node('span', 'stamp', time));
    body.append(head, node('div', 'content' + (label === 'Ran' || label === 'Output' ? ' code' : ''), msg));
    row.append(badge, body);
    if (answer)
        row.append(tool('copy', 'Copy answer', () => {
            send('copy', {text : msg});
            toast('Copied')
        }));
    $('entries').append(row);
    if ($('entries').children.length > 110)
        $('entries').firstChild.remove();
}
function showTask(task)
{
    current = task;
    plan = task?.plan || null;
    thought = '';
    const entries = $('entries');
    entries.replaceChildren();
    sync();
    if (!task)
        return;
    // A command typed with ">" has no spoken answer, so its output is the result.
    const answered = task.events.some(x => x.label === 'Aster' || x.label === 'Stopped');
    const outcome = task.events.filter(x => answered ? x.label === 'Aster' || x.label === 'Stopped' : x.label === 'Output');
    const steps = task.events.filter(x => !outcome.includes(x));
    if (task.outcome && steps.length)
    {
        const count = task.actions || steps.filter(x => x.label === 'Executed' || x.label === 'Ran').length;
        const duration = Math.max(1, Math.round((task.ended - task.started) / 1000));
        const seconds = duration >= 60 ? Math.floor(duration / 60) + 'm ' + duration % 60 + 's' : duration + 's';
        const label = count ? count + (count === 1 ? ' action' : ' actions') : 'Activity';
        const details = node('details', 'trace'), summary = node('summary', '', label + '  ·  ' + seconds);
        summary.prepend(glyph('check'));
        summary.append(node('div', 'space'), glyph('down'));
        details.append(summary);
        for (const s of steps)
        {
            entry(s);
            details.append(entries.lastChild)
        }
        entries.append(details)
    }
    for (const event of outcome)
        entry(event);
    $('timeline').scrollTop = 0;
}
function saveCommand(value)
{
    if (!value)
        return;
    send('bookmark', {text : value});
}
function showDialog(kind, title)
{
    hidePopup();
    if (!modal)
        returnFocus = document.activeElement;
    modal = kind;
    $('heading').textContent = title;
    $('dialog').className = kind;
    $('veil').hidden = false;
    $('workspace').inert = true;
    panel.replaceChildren();
    foot.replaceChildren();
    panel.scrollTop = 0;
    $('dialog').querySelector('[data-cmd=dismiss]').focus()
}
function closeDialog()
{
    hidePopup();
    modal = '';
    $('veil').hidden = true;
    $('workspace').inert = false;
    panel.replaceChildren();
    foot.replaceChildren();
    returnFocus?.focus();
    returnFocus = null;
}
function dismiss()
{
    if (!popup.hidden)
    {
        hidePopup();
        return
    }
    if (modal === 'review')
        send('deny', {id : reviewId});
    else if (modal === 'settings')
        send('cancelSettings');
    else
        closeDialog()
}
function hidePopup()
{
    popup.hidden = true;
    popup.replaceChildren()
}
function menu(anchor, items, selected, choose)
{
    hidePopup();
    const rect = anchor.getBoundingClientRect();
    for (const [key, label, symbol] of items)
    {
        let b = button('', () => {
            hidePopup();
            anchor.focus();
            choose(key)
        }, 'option' + (key === selected ? ' on' : ''));
        b.setAttribute('role', 'option');
        b.setAttribute('aria-selected', key === selected);
        if (symbol)
            b.append(glyph(symbol));
        b.append(node('span', '', label));
        if (key === selected)
            b.append(glyph('check'));
        popup.append(b)
    }
    popup.hidden = false;
    popup.setAttribute('role', 'listbox');
    popup.style.width = Math.min(innerWidth - 26, Math.max(rect.width, 245)) + 'px';
    popup.style.left = Math.max(10, Math.min(innerWidth - popup.offsetWidth - 12, rect.left)) + 'px';
    popup.style.top =
        Math.max(53, rect.bottom + popup.offsetHeight + 10 > innerHeight ? rect.top - popup.offsetHeight - 6
                                                                         : rect.bottom + 6) +
        'px';
    (popup.querySelector('.on') || popup.firstChild)?.focus({preventScroll : true})
}
document.addEventListener('pointerdown', e => {
    if (!popup.contains(e.target))
        hidePopup()
});
panel.addEventListener('scroll', hidePopup);
window.addEventListener('resize', hidePopup);
function row(label, hint, control)
{
    const el = node('div', 'row'), col = node('div', 'space');
    col.append(node('b', '', label));
    if (hint)
        col.append(node('p', 'hint', hint));
    el.append(col, control);
    return el
}
function toggle(label, hint, key)
{
    const b = button('', () => {
        draft[key] = !draft[key];
        b.setAttribute('aria-checked', draft[key])
    }, '');
    b.append(node('i', 'switch'));
    b.setAttribute('aria-label', label);
    b.setAttribute('role', 'switch');
    b.setAttribute('aria-checked', draft[key]);
    panel.append(row(label, hint, b))
}
function segmented(label, hint, key, options)
{
    const group = node('div', 'segment');
    group.setAttribute('role', 'radiogroup');
    group.setAttribute('aria-label', label);
    for (const [value, text] of options)
    {
        const b = button(text, () => {
            draft[key] = value;
            group.querySelectorAll('button').forEach(x => x.setAttribute('aria-checked', x === b))
        }, '');
        b.setAttribute('role', 'radio');
        b.setAttribute('aria-checked', draft[key] === value);
        group.append(b)
    }
    panel.append(row(label, hint, group))
}
function select(label, key, options, changed)
{
    const field = node('div', 'field'), cap = node('label', '', label),
          value = node('span', '', draft[key] || 'Unavailable');
    const pick = button('', () => menu(pick, options.map(x => [x, x]), draft[key], v => {
                                draft[key] = v;
                                value.textContent = v;
                                changed?.(v)
                            }), 'pick');
    pick.setAttribute('aria-label', label);
    pick.setAttribute('aria-haspopup', 'listbox');
    pick.disabled = !options.length;
    pick.append(value, glyph('down'));
    field.append(cap, pick);
    panel.append(field)
}
function field(label, key, secret = false)
{
    const el = node('div', 'field'), box = node('input');
    box.type = secret ? 'password' : 'text';
    box.autocomplete = 'off';
    box.value = draft[key] || '';
    box.setAttribute('aria-label', label);
    if (secret && settings.hasKey && !draft.forget)
        box.placeholder = 'Stored for this session';
    box.oninput = () => {
        draft[key] = box.value;
        if (key === 'url')
        {
            draft.forget = true;
            draft.key = '';
            let p = panel.querySelector('input[type=password]');
            p.value = '';
            p.placeholder = ''
        }
    };
    el.append(node('label', '', label), box);
    panel.append(el)
}
let tab = 0;
function drawSettings(page)
{
    tab = page;
    panel.replaceChildren();
    hidePopup();
    const tabs = node('div', 'tabs');
    clearInterval(usageTimer);
    ['Voice', 'Control', 'Model', 'System', 'Memory'].forEach((t, i) =>
                                              tabs.append(button(t, () => drawSettings(i), page === i ? 'on' : '')));
    panel.append(tabs);
    send('meter', {text : page === 0 && settings.mics.includes(draft.mic) ? draft.mic : ''});
    if (page === 0)
    {
        const phrase = 'the wake phrase';
        toggle('Jarvis mode',
               'On: say “Jarvis” or “Wake up, daddy’s home”, and replies end with “sir”. Off: say “Hey Aster”.', 'jarvis');
        select('Microphone', 'mic', settings.mics, v => send('meter', {text : v}));
        const level = node('div', 'level'), bar = node('i');
        level.id = 'micLevel';
        level.append(bar);
        const line = row('Input level', 'Speak to check that this microphone hears you.', level);
        line.querySelector('.hint').id = 'micHint';
        panel.append(line);
        panel.append(row('Input devices',
                         settings.mics.includes(draft.mic) ? 'Used for ' + phrase + ' and F9.'
                                                           : 'Selected microphone is disconnected.',
                         tool('refresh', 'Refresh microphones', () => send('refresh'))));
        toggle('Listen for ' + phrase, settings.modernVoice ? 'Wake word and speech run on this PC. Nothing is recorded.'
                                                            : 'Listen locally while idle.', 'wake');
        if (settings.modernVoice)
            segmented('Wake sensitivity', 'Higher hears you from further away but may wake by mistake.', 'sensitivity',
                      [ [ 'low', 'Low' ], [ 'normal', 'Normal' ], [ 'high', 'High' ] ]);
        if (settings.modernVoice)
            toggle('Keep listening after a command', 'Add something or change your mind without the wake word. Ends after 45 quiet seconds or “that’s all”.', 'follow');
        toggle('Speak replies', 'Read answers aloud.', 'talk');
        select('Reply voice', 'voice', settings.voices);
        const preview = button('Preview voice', () => send('preview', {text : draft.voice}), 'secondary', 'play');
        preview.id = 'sample';
        panel.append(preview, node('p', 'hint engine', 'Speech engine · ' + settings.engine))
    }
    else if (page === 3)
    {
        panel.append(updateRow());
        toggle('Check for updates automatically', 'Asks GitHub once a day. Nothing installs by itself.', 'updates');
        const box = node('div', 'usage');
        box.id = 'usage';
        box.append(node('div', 'empty', 'Measuring…'));
        panel.append(box);
        const actions = node('div', 'actions');
        actions.append(button('Unload models now', () => send('unload'), 'secondary', 'chip'),
                       button('Open log folder', () => send('logs'), 'secondary', 'folder'),
                       button('Quit Aster', () => send('quit'), 'secondary danger', 'power'));
        panel.append(actions, node('p', 'hint',
                                   'Logs record timings and errors only. Tasks, typed text, speech and screenshots are never written to disk, except reminders that are still waiting, commands you save and what you ask Aster to remember. Build ' +
                                       settings.version + '.'),
                     node('p', 'credit', 'Aster by xilostef · github.com/xilostef/aster'));
        send('usage');
        usageTimer = setInterval(() => send('usage'), 2500)
    }
    else if (page === 4)
        drawMemory();
    else if (page === 1)
    {
        toggle('Review every action',
               'Otherwise, routine steps run automatically. Sensitive or unclear actions pause for approval.',
               'strict');
        toggle('Run commands',
               'Let Aster use PowerShell. Commands that only read information run directly. Anything else shows you the command first.',
               'commands');
        toggle('Use the bar while working', 'A slim bar at the bottom of the screen shows what Aster does and its answers, so you do not need this window.', 'dock');
        toggle('Stay on the bar after a task', 'The answer stays there and nothing covers the result. The arrow on the bar brings the window back.', 'stay');
        toggle('Always on top', 'Keep the main window above other apps.', 'pin');
        toggle('Keep running in the tray', 'Closing the window keeps Aster listening in the notification area.', 'tray');
        toggle('Start with Windows', 'Open quietly in the tray when you sign in.', 'startup');
        toggle('Reduce motion', 'Use a still waveform and fewer transitions.', 'reduce');
        panel.append(row('Keyboard shortcuts', 'Stop anytime with F8 or by pressing Esc twice. Switch to the bar with Ctrl+Shift+Space.',
                         glyph('keys')));
        panel.append(node(
            'p', 'hint',
            'Review checks can miss a consequence. Keep private information off screen and supervise tasks that change files or accounts.'))
    }
    else
    {
        toggle('Enable screen tasks', 'The latest primary display and task context go to the selected model.',
               'vision');
        if (!settings.local)
            panel.append(row('Built-in model', settings.localLabel + ' · not installed yet', button('Set up', () => {
                                 dismiss();
                                 send('setupOpen')
                             })));
        if (settings.local && settings.outdated)
            panel.append(row('Better model', 'Faster and finds more on your screen', button('Get it', () => {
                                 dismiss();
                                 send('setupOpen')
                             })));
        if (settings.local)
            panel.append(row('Built-in model', settings.localLabel + ' · runs on this computer', button('Use local', () => {
                                 draft.url = settings.localUrl;
                                 draft.model = settings.localId;
                                 draft.key = '';
                                 draft.forget = true;
                                 draft.vision = true;
                                 drawSettings(2)
                             })));
        field('Chat completions endpoint', 'url');
        field('Model ID', 'model');
        field('API key · session only', 'key', true);
        segmented('Unload when idle', 'Frees up to 19 GB of video memory. The next task reloads it in a few seconds.',
                  'idle', [ [ 2, '2 min' ], [ 5, '5 min' ], [ 15, '15 min' ], [ 60, '1 hour' ] ]);
        panel.append(node(
            'p', 'hint',
            'Use HTTPS or loopback HTTP. The built-in model needs no key. Custom connection details reset when Aster closes.'))
    }
    foot.replaceChildren(button('Cancel', dismiss), button('Save changes', () => {
                             const {url, model, key, forget, startup, ...prefs} = draft;
                             send('save', {prefs, url, model, key, forget, startup})
                         }, 'primary'))
}
// The list applies at once. Only the switch waits for Save changes.
function drawMemory()
{
    toggle('Use memory', 'Aster remembers only what you ask it to, and uses what fits a task. It stays on this PC.', 'memory');
    const add = node('div', 'listrow'), box = node('input', 'search');
    box.id = 'memoryNew';
    box.maxLength = 200;
    box.placeholder = 'Something to remember, such as: my project folder is D:\\Work';
    box.setAttribute('aria-label', 'New memory');
    const save = () => box.value.trim() && send('memoryAdd', {text : box.value});
    box.onkeydown = e => {
        if (e.key === 'Enter' && !e.isComposing)
            save()
    };
    add.append(box, button('Add', save, 'secondary'));
    const rows = node('div', '');
    rows.id = 'memories';
    panel.append(add, rows);
    drawMemories()
}
function drawMemories()
{
    const rows = $('memories'), items = settings.memories || [];
    rows.replaceChildren();
    for (const text of [...items].reverse())
    {
        const line = node('div', 'listrow'), box = node('input', 'search');
        box.value = text;
        box.maxLength = 200;
        box.setAttribute('aria-label', 'Memory');
        box.onchange = () => box.value.trim() ? send('memoryEdit', {was : text, text : box.value}) : (box.value = text);
        line.append(box, tool('trash', 'Forget this', () => send('memoryRemove', {was : text})));
        rows.append(line)
    }
    if (!items.length)
        return rows.append(node('div', 'empty', 'Nothing yet. Say “remember that…” or add it here.'));
    // The first click only asks.
    const clear = button('Forget everything', () => {
        if (clear.dataset.sure)
            return send('memoryClear');
        clear.dataset.sure = 1;
        clear.textContent = 'Really forget all ' + items.length + '?'
    }, 'secondary danger');
    const actions = node('div', 'actions');
    actions.append(clear);
    rows.append(actions, node('p', 'hint', 'Kept as plain text in memory.json. Do not add passwords. Changes to this list apply at once.'))
}
function list(kind)
{
    const history = kind === 'history';
    showDialog(kind, history ? 'Session history' : 'Saved commands');
    const box = node('input', 'search');
    box.placeholder = history ? 'Search tasks' : 'Search commands';
    let container = node('div', '');
    panel.append(box, container);
    function render()
    {
        container.replaceChildren();
        const source = history ? tasks : saved;
        source.filter(t => (history ? t.goal : t).toLowerCase().includes(box.value.toLowerCase())).forEach(item => {
            const text = history ? item.goal : item;
            const line = node('div', 'listrow'), b = button('', () => {
                                                     closeDialog();
                                                     if (history)
                                                         showTask(item);
                                                     else
                                                         fill(text)
                                                 }, 'option', history ? 'history' : 'star');
            b.title = text;
            b.append(node('span', '', text));
            line.append(b);
            line.append(history ? tool('edit', 'Reuse command', () => fill(text))
                                : tool('trash', 'Remove command', () => saveCommand(text)));
            container.append(line);
        });
        if (!container.children.length)
            container.append(node('div', 'empty',
                                  box.value ? 'No matches'
                                  : history ? 'Tasks you run appear here until you close Aster.'
                                            : 'Use the star in the composer to save a command on this device.'))
    }
    box.oninput = render;
    render();
    box.focus();
    if (history && tasks.length)
        foot.append(button('Clear session', () => {
            tasks = [];
            showTask(null);
            closeDialog()
        }));
    foot.prepend(node('span', 'hint space', history ? 'In memory only' : 'Saved locally as plain text'))
}
function options(kind)
{
    let apps = kind === 'app';
    showDialog(kind, apps ? 'Open an app' : 'Try a task');
    const ideas = apps ? [ 'Calculator', 'Notepad', 'Paint', 'File Explorer' ] : [
        'Summarize the visible page in three bullets.', 'Tell me what to do next in this window.',
        'Open Paint and draw a house.', 'Open a new Notepad and write a short poem about the sea.', 'What is 15% of 80?',
        'Remind me at 5 pm to stretch.', 'Snap this window to the left.', 'Take a screenshot.'
    ];
    ideas.forEach(text => panel.append(button(text, () => {
        closeDialog();
        if (apps)
            start('Open ' + text, false);
        else
            fill(text)
    }, 'option', apps ? 'grid' : 'spark')))
}
function review(d)
{
    reviewId = d.id;
    showDialog('review', d.heading || 'Review before continuing');
    if (d.rows)
    {
        const head = node('div', 'reviewHead'), chip = node('span', 'chip ' + (d.tone || 'warn'), d.tone === 'info' ? 'Confirm' : 'Needs your approval');
        chip.prepend(glyph(d.tone === 'info' ? 'info' : 'alert'));
        head.append(chip, node('h3', '', d.action || d.proposal));
        const facts = node('dl', 'facts');
        for (const [k, v] of d.rows)
            if (v)
                facts.append(node('dt', '', k), node('dd', k === 'Command' ? 'code' : '', v));
        panel.append(head, facts, node('p', 'hint', d.hint || 'Check the target and its consequences. Approving sends this one input; Aster asks again for the next sensitive step.'));
    }
    else
        panel.append(node('h3', '', d.proposal), node('div', 'content', d.detail));
    if (d.image)
    {
        let img = node('img');
        img.alt = 'Current desktop and proposed target';
        img.src = 'data:image/jpeg;base64,' + d.image;
        img.onclick = () => img.classList.toggle('large');
        panel.append(img)
    }
    foot.append(button('Cancel task', dismiss),
                button(d.approve || 'Approve once', () => send('allow', {id : d.id}), 'primary', d.approve ? 'shield' : 'check'));
    foot.firstChild.focus();
}
function command(c)
{
    if (modal && [ 'bar', 'pin', 'settings' ].includes(c))
        return;
    if (running && [ 'history', 'library', 'app', 'help', 'new', 'settings', 'shortcuts' ].includes(c))
        return toast('Stop the current task first with F8.');
    switch (c)
    {
    case 'dismiss':
        dismiss();
        break;
    case 'new':
        send('fresh');
        showTask(null);
        fill('');
        break;
    case 'run':
        start(input.value);
        break;
    case 'screen':
        start('Summarize my screen in two concise sentences.', true);
        break;
    case 'options':
        menu($('mode'),
             [
                 [ 0, settings.prefs.strict ? 'Review each step' : 'Computer control', 'monitor' ],
                 [ 2, 'Show me', 'cursor' ],
                 [ 1, 'View only', 'scan' ]
             ],
             screenOnly ? 1 : showMe ? 2 : 0, v => {
                 send('viewMode', {id : v})
             });
        break;
    case 'bookmark':
        saveCommand(current.goal);
        break;
    case 'bookmarkDraft':
        saveCommand(input.value.trim());
        break;
    case 'reuse':
        fill(current.goal);
        break;
    case 'library':
    case 'history':
        list(c);
        break;
    case 'version':
        if (update?.state === 'available')
            showUpdate();
        else if (!running)
        {
            tab = 3;
            send('settings')
        }
        break;
    case 'shortcuts':
        showDialog(c, 'Keyboard shortcuts');
        for (let [a, b] of [[ 'Speak', 'F9' ], [ 'Stop task or speech', 'F8' ], [ 'Stop task', 'Esc Esc' ], [ 'Run task', 'Enter' ],
                            [ 'New line', 'Shift + Enter' ], [ 'New task', 'Ctrl + N' ], [ 'History', 'Ctrl + H' ],
                            [ 'Settings', 'Ctrl + ,' ], [ 'Switch to the bar', 'Ctrl + Shift + Space' ]])
            panel.append(row(a, '', node('kbd', '', b)));
        break;
    case 'app':
    case 'help':
        options(c);
        break;
    case 'listen':
        send(screenOnly ? 'lookListen' : 'listen');
        break;
    default:
        send(c);
    }
}
document.querySelectorAll('[data-cmd]').forEach(b => b.onclick = () => command(b.dataset.cmd));
$('veil').onclick = e => {
    if (e.target === $('veil') && modal !== 'review')
        dismiss()
};
input.oninput = sizeInput;
document.addEventListener('keydown', e => {
    if (e.key === 'Escape')
    {
        dismiss();
        return
    }
    if (!popup.hidden && [ 'ArrowUp', 'ArrowDown' ].includes(e.key))
    {
        e.preventDefault();
        const options = [...popup.children ];
        options[(options.indexOf(document.activeElement) + (e.key === 'ArrowUp' ? -1 : 1) + options.length) %
                options.length]
            .focus();
        return;
    }
    if (modal)
    {
        if (e.key === 'Tab')
        {
            const a = [...$('dialog').querySelectorAll('input,button:not(:disabled)') ];
            if (e.shiftKey && document.activeElement === a[0])
            {
                a.at(-1).focus();
                e.preventDefault()
            }
            else if (!e.shiftKey && document.activeElement === a.at(-1))
            {
                a[0].focus();
                e.preventDefault()
            }
        }
        return
    }
    if (e.key === 'Enter' && e.target === input && !e.shiftKey && !e.isComposing)
    {
        e.preventDefault();
        start(input.value)
    }
    if (e.ctrlKey)
    {
        const k = e.key.toLowerCase(), a = k === 'n'                 ? 'new'
                                           : k === 'h'               ? 'history'
                                           : k === ','               ? 'settings'
                                           : e.shiftKey && k === ' ' ? 'bar'
                                                                     : '';
        if (a)
        {
            e.preventDefault();
            command(a)
        }
    }
});
// "at" is the real time of events that happened before this page was open.
host.addEventListener('message', ({data : {type, data : d, at = Date.now()}}) => {
    switch (type)
    {
    case 'settings': {
        // Setup finished while Settings is open: keep the edits, but do not switch the new model off again on saving.
        const installed = draft && settings && ((!settings.local && d.local) || (settings.outdated && !d.outdated));
        settings = d;
        saved = d.saved || [];
        if (installed)
        {
            Object.assign(draft, {vision : d.prefs.vision, voice : d.prefs.voice, url : d.endpoint, model : d.model});
            drawSettings(tab)
        }
        break;
    }
    case 'openSettings':
        showDialog('settings', 'Settings');
        draft = {...settings.prefs, url : settings.endpoint, model : settings.model, key : '', startup : settings.startup};
        drawSettings(tab);
        break;
    case 'devices':
        settings.mics = d;
        drawSettings(0);
        toast('Microphones refreshed');
        break;
    case 'closeSettings':
        draft = null;
        clearInterval(usageTimer);
        closeDialog();
        break;
    case 'saved':
        toast('Settings saved', 'ok');
        break;
    case 'bookmarks':
        saved = d;
        if (modal === 'library')
            list('library');
        toast('Saved commands updated');
        break;
    case 'memories':
        // Emptied only when it was added, so a refused text can be corrected.
        if ($('memoryNew') && d.length > (settings.memories || []).length)
            $('memoryNew').value = '';
        settings.memories = d;
        if ($('memories'))
            drawMemories();
        break;
    case 'ear':
        ear = d.startsWith('Say') ? 'Wake word on' : d;
        if (d !== 'Listening…' && !d.startsWith('Still'))
            heard = '';
        if (!heard)
            $('ear').textContent = ear;
        speech = d === 'Speaking';
        break;
    case 'begin':
        closeDialog();
        running = true;
        paused = false;
        why = '';
        lastState = 'Starting';
        $('stats').textContent = '';
        showTask({goal : d || 'Voice command', started : at, events : []});
        plan = null;
        thought = '';
        break;
    case 'transcript':
        if (current)
            current.goal = d;
        break;
    case 'status':
        lastState = d.text;
        paused = d.paused;
        break;
    case 'paused':
        paused = d.on;
        why = d.why;
        break;
    case 'progress':
        if (current)
            current.actions = d.actions;
        $('stats').textContent =
            (plan?.steps?.length > 1 ? 'Plan ' + Math.min(plan.done + 1, plan.steps.length) + '/' + plan.steps.length + '  ·  ' : '') +
            'Step ' + d.observations + '  ·  ' + d.actions + (d.actions === 1 ? ' action' : ' actions') +
            (d.compactions ? '  ·  ' + d.compactions + (d.compactions === 1 ? ' compaction' : ' compactions') : '');
        break;
    case 'log': {
        if (!running || !current)
        {
            if (d.label !== 'Voice')
                toast(d.msg);
            break
        }
        if (d.label === 'You')
        {
            current.goal = d.msg;
            break
        }
        if (d.label === 'Plan')
            break;
        d.time = new Date(at).toLocaleTimeString([], {hour : '2-digit', minute : '2-digit'});
        if (d.label === 'Aster')
        {
            current.answer = d.msg;
            thought = '';
        }
        current.events.push(d);
        if (current.events.length > 110)
            current.events.shift();
        let near = $('timeline').scrollHeight - $('timeline').scrollTop - $('timeline').clientHeight < 65;
        entry(d);
        if (near)
            $('timeline').scrollTop = $('timeline').scrollHeight;
        break
    }
    case 'finish':
        running = paused = listening = false;
        thought = '';
        if (current)
        {
            current.outcome = d;
            current.ended = at;
            tasks.unshift(current);
            tasks = tasks.slice(0, 30);
            showTask(current)
        }
        if (modal === 'review')
            closeDialog();
        $('stats').textContent = '';
        break;
    case 'mode':
        // Also changed by the switch in the bar.
        screenOnly = d === 1;
        showMe = d === 2;
        break;
    case 'review':
        review(d);
        break;
    case 'dismiss':
        if (modal === 'review')
            closeDialog();
        break;
    case 'preview':
        if ($('sample'))
        {
            $('sample').disabled = d;
            $('sample').textContent = d ? 'Speaking…' : 'Preview voice'
        }
        break;
    case 'error':
        toast(d, 'error');
        break;
    case 'plan':
        plan = d;
        if (current)
            current.plan = d;
        break;
    case 'thought':
        thought = d;
        break;
    case 'listening':
        listening = d;
        break;
    case 'open':
        document.body.classList.toggle('open', !!d);
        $('listen').title = d ? 'Stop listening' : 'Speak  ·  F9';
        $('listen').setAttribute('aria-label', d ? 'Stop listening' : 'Speak');
        break;
    case 'hearing':
        // The words so far, where the page says what the microphone does.
        heard = d;
        $('ear').textContent = d ? '“' + d + '”' : ear;
        break;
    case 'level': {
        const v = Math.max(0, Math.min(1, d));
        if ($('micLevel'))
        {
            $('micLevel').firstChild.style.width = (v * 100) + '%';
            if (v > .08)
                $('micHint').textContent = 'Signal detected · this microphone works';
        }
        $('hearing').querySelectorAll('i').forEach((b, i) => b.style.transform =
                                                       'scaleY(' + Math.max(.12, Math.min(1, v * (1.5 - Math.abs(i - 4) * .16) + .05 * Math.sin(Date.now() / 120 + i))) + ')');
        $('meter').querySelectorAll('i').forEach((b, i) => b.style.transform =
                                                     'scaleY(' + Math.max(.18, Math.min(1, v * (1.6 - Math.abs(i - 2) * .28))) + ')');
        return
    }
    case 'setup':
        setup = d;
        break;
    case 'update':
        update = d;
        $('updateRow')?.replaceWith(updateRow());
        break;
    case 'toast':
        toast(d.text, d.kind, d.stay);
        break;
    case 'usage': {
        const box = $('usage');
        if (!box)
            break;
        box.replaceChildren();
        for (const [k, label] of [[ 'model', 'Vision model' ], [ 'gpu', 'GPU' ], [ 'server', 'Model process' ],
                                  [ 'app', 'Aster memory' ], [ 'cpu', 'Aster CPU' ], [ 'voice', 'Voice' ],
                                  [ 'latency', 'Screen steps' ]])
        {
            const line = node('div', 'stat');
            line.append(node('span', '', label), node('b', '', d[k]));
            box.append(line)
        }
        break;
    }
    }
    sync()
});
$('notice').onclick = () => $('notice').hidden = true;
send('ready');

// Draw only while the welcome view is visible. Reduced-motion mode renders a still.
const wave = $('wave'), g = wave.getContext('2d');
let frameTime = -1, still = false;
function ribbon(ms)
{
    if (document.hidden || $('home').hidden || modal)
    {
        still = false;
        return
    }
    let reduced = settings?.prefs.reduce || matchMedia('(prefers-reduced-motion: reduce)').matches;
    if (ms - frameTime < 41 || reduced && still)
        return;
    frameTime = ms;
    let w = wave.clientWidth, h = wave.clientHeight, ratio = Math.min(devicePixelRatio, 2);
    if (!w || !h)
        return;
    if (wave.width !== Math.round(w * ratio) || wave.height !== Math.round(h * ratio))
    {
        wave.width = Math.round(w * ratio);
        wave.height = Math.round(h * ratio)
    }
    g.setTransform(ratio, 0, 0, ratio, 0, 0);
    g.clearRect(0, 0, w, h);
    const t = reduced ? 0 : ms * .00034;
    still = reduced;
    g.globalCompositeOperation = 'source-over';
    g.save();
    g.translate(w * .5, h * .54);
    g.scale(w * .47, h * .49);
    const aura = g.createRadialGradient(0, 0, 0, 0, 0, 1);
    aura.addColorStop(0, '#7745ff31');
    aura.addColorStop(.56, '#6227de15');
    aura.addColorStop(1, '#4827be00');
    g.fillStyle = aura;
    g.fillRect(-1, -1, 2, 2);
    g.restore();
    g.globalCompositeOperation = 'lighter';
    const length = Math.min(w * .97, 790), offset = (w - length) / 2;
    for (let k = 0; k < 3; k++)
    {
        const color = g.createLinearGradient(offset, 0, w - offset, 0);
        let tones = [
            [ '#744cff', '#8943ff', '#c694ff', '#7646ff', '#6440fb' ],
            [ '#434efa', '#7045fb', '#9778ff', '#9845fa', '#e46fff' ],
            [ '#995cff', '#c577fa', '#875eff', '#5b69ff', '#7764ff' ]
        ][k];
        color.addColorStop(0, '#4725c000');
        color.addColorStop(.10, tones[0] + '36');
        color.addColorStop(.32, tones[1]);
        color.addColorStop(.51, tones[2]);
        color.addColorStop(.68, tones[3]);
        color.addColorStop(.90, tones[4] + '44');
        color.addColorStop(1, '#5426dd00');
        g.strokeStyle = color;
        const count = k === 0 ? 39 : 26;
        for (let j = 0; j <= count; j++)
        {
            const v = j / count;
            g.globalAlpha = (k === 0 ? .34 : .23) * (.33 + .67 * Math.sin(Math.PI * v));
            g.lineWidth = .78;
            g.beginPath();
            for (let i = 0; i <= 150; i++)
            {
                let u = i / 150, x = (u - .5) * 2;
                let env = Math.exp(-4.9 * x * x), a = 2 * Math.PI * u;
                let phase = x * 8.7 + .46 * Math.sin(t + k) + k * 2.05 + v * 1.35;
                let y = env *
                        (Math.sin(phase) * (.24 + .39 * v) + .23 * Math.cos(phase * 1.72 - 1.9 * v + t * .42) +
                         .14 * Math.sin(t * 1.3 + k)) *
                        h * .49;
                y += h * .043 * Math.sin(a * 2.6 + k + t * .72 + v * 2);
                g.lineTo(offset + length * u, h * .53 + y);
            }
            g.stroke();
            if (j % 7 === 0)
            {
                g.lineWidth = 4;
                g.globalAlpha = .042;
                g.stroke()
            }
        }
    }
    g.globalAlpha = 1;
}
window.addEventListener('resize', () => still = false);
// About 24 frames a second, only while the welcome view is on screen.
function loop(ms)
{
    ribbon(ms);
    requestAnimationFrame(loop)
}
requestAnimationFrame(loop);
