const { app, BrowserWindow, WebContentsView, ipcMain, Menu, shell, session, dialog } = require('electron');
const path = require('node:path');
const fs = require('node:fs');
const smokeTest = process.argv.includes('--hype-smoke');
if (smokeTest) app.setPath('userData', fs.mkdtempSync(path.join(require('node:os').tmpdir(), 'hype-test-')));

const INTERNAL = new Set(['newtab', 'history', 'bookmarks', 'downloads', 'settings']);
let win, active = 0, nextId = 1, tabs = [], closed = [], data, saveTimer, headerHeight = 91;
const defaults = () => ({ profileVersion: 2, theme: 'dark', accent: 'graphite', wallpaper: 'solid', bookmarks: [], history: [], downloads: [], shortcuts: [
  { title: 'Google', url: 'https://www.google.com' }, { title: 'YouTube', url: 'https://www.youtube.com' },
  { title: 'Википедия', url: 'https://ru.wikipedia.org' }, { title: 'GitHub', url: 'https://github.com' }
] });
const dataFile = () => path.join(app.getPath('userData'), 'profile.json');
function readData() {
  try {
    const saved = JSON.parse(fs.readFileSync(dataFile(), 'utf8'));
    if (!saved.profileVersion && saved.accent === 'violet' && saved.wallpaper === 'orbit') {
      saved.accent = 'graphite'; saved.wallpaper = 'solid';
    }
    return { ...defaults(), ...saved, profileVersion: 2 };
  }
  catch { return defaults(); }
}
function saveData() {
  clearTimeout(saveTimer);
  saveTimer = setTimeout(() => {
    try { fs.mkdirSync(path.dirname(dataFile()), { recursive: true }); fs.writeFileSync(dataFile(), JSON.stringify(data, null, 2)); }
    catch (error) { console.error(error); }
  }, 150);
}
function current() { return tabs[active]; }
function state() {
  const tab = current();
  return { tabs: tabs.map(t => ({ id: t.id, title: t.title, url: t.url, favicon: t.favicon, loading: t.loading, internal: t.internal })), active,
    canBack: !!tab && tab.pos > 0, canForward: !!tab && tab.pos < tab.entries.length - 1,
    maximized: !!win && win.isMaximized(), data };
}
function publish() { if (win && !win.isDestroyed()) win.webContents.send('browser:state', state()); }
function layout() {
  if (!win || win.isDestroyed()) return;
  const [width, height] = win.getContentSize();
  for (const t of tabs) if (t.view) {
    const visible = t === current() && !t.internal;
    t.view.setVisible(visible);
    if (visible) t.view.setBounds({ x: 0, y: headerHeight, width, height: Math.max(0, height - headerHeight) });
  }
}
function changed() { layout(); publish(); }
function makeTab(url = 'hype://newtab', select = true) {
  const tab = { id: nextId++, title: 'Новая вкладка', url: 'hype://newtab', internal: true, loading: false,
    entries: [], pos: -1, expected: null, view: null };
  tabs.push(tab);
  if (select) active = tabs.length - 1;
  navigate(tab, url);
  return tab;
}
function internalName(url) { const match = /^hype:\/\/([a-z]+)$/.exec(url); return match && INTERNAL.has(match[1]) ? match[1] : null; }
function normalize(input) {
  const s = String(input || '').trim();
  if (!s) return 'hype://newtab';
  if (internalName(s)) return s;
  if (/^https?:\/\//i.test(s)) { try { return new URL(s).href; } catch {} }
  if (/^(localhost|\d{1,3}(\.\d{1,3}){3})(:\d+)?(\/|$)/i.test(s) || /^[^\s/]+\.[^\s/]+(\/.*)?$/.test(s)) {
    try { return new URL('https://' + s).href; } catch {}
  }
  return 'https://www.google.com/search?q=' + encodeURIComponent(s);
}
function titleForInternal(name) { return ({ newtab: 'Новая вкладка', history: 'История', bookmarks: 'Закладки', downloads: 'Загрузки', settings: 'Настройки' })[name]; }
function recordEntry(tab, url) {
  if (tab.entries[tab.pos] === url) return;
  tab.entries = tab.entries.slice(0, tab.pos + 1); tab.entries.push(url); tab.pos = tab.entries.length - 1;
}
function remember(tab) {
  if (tab.internal || !/^https?:/.test(tab.url)) return;
  data.history.unshift({ title: tab.title || tab.url, url: tab.url, time: Date.now() });
  data.history = data.history.slice(0, 1000); saveData();
}
function ensureView(tab) {
  if (tab.view) return tab.view;
  const view = new WebContentsView(); tab.view = view;
  win.contentView.addChildView(view); view.setVisible(false);
  const wc = view.webContents;
  wc.setWindowOpenHandler(({ url }) => { if (/^https?:/i.test(url)) makeTab(url); return { action: 'deny' }; });
  wc.on('before-input-event', handleKey);
  wc.on('did-start-loading', () => { if (!tab.internal) { tab.loading = true; publish(); } });
  wc.on('did-stop-loading', () => { tab.loading = false; publish(); });
  wc.on('page-title-updated', (_event, title) => { if (!tab.internal) { tab.title = title || tab.url; publish(); } });
  wc.on('page-favicon-updated', (_event, icons) => { if (!tab.internal) { tab.favicon = icons[0] || ''; publish(); } });
  const committed = (_event, url) => {
    if (tab.internal || !/^https?:/i.test(url)) return;
    if (tab.expected) { tab.entries[tab.pos] = url; tab.expected = null; }
    else if (tab.url !== url) recordEntry(tab, url);
    tab.url = url; remember(tab); publish();
  };
  wc.on('did-navigate', committed); wc.on('did-navigate-in-page', committed);
  wc.on('did-fail-load', (_e, code, _desc, url, mainFrame) => {
    if (mainFrame && code !== -3 && !tab.internal) { tab.loading = false; tab.expected = null; tab.title = 'Страница недоступна'; tab.error = url; publish(); }
  });
  return view;
}
function navigate(tab, input, push = true) {
  if (!tab) return;
  const url = normalize(input), name = internalName(url);
  if (push) recordEntry(tab, url);
  tab.url = url; tab.internal = !!name; tab.error = null; tab.loading = false; tab.favicon = '';
  if (name) { tab.title = titleForInternal(name); tab.expected = null; }
  else {
    tab.title = new URL(url).hostname; tab.expected = url; tab.loading = true;
    const view = ensureView(tab);
    view.webContents.loadURL(url).catch(() => {});
  }
  changed();
}
function selectTab(index) { if (index >= 0 && index < tabs.length) { active = index; changed(); } }
function closeTab(index) {
  const tab = tabs[index]; if (!tab) return;
  closed.unshift(tab.url); closed = closed.slice(0, 20);
  if (tab.view) { win.contentView.removeChildView(tab.view); tab.view.webContents.close(); }
  tabs.splice(index, 1);
  if (!tabs.length) { active = 0; makeTab(); }
  else { if (index < active) active--; else if (index === active) active = Math.min(active, tabs.length - 1); changed(); }
}
function moveHistory(delta) {
  const tab = current(), pos = tab.pos + delta;
  if (pos >= 0 && pos < tab.entries.length) { tab.pos = pos; navigate(tab, tab.entries[pos], false); }
}
function reload() {
  const tab = current(); if (tab && !tab.internal) navigate(tab, tab.url, false);
}
function focusAddress() { win.webContents.focus(); win.webContents.send('browser:focus-address'); }
function handleKey(event, input) {
  if (input.type !== 'keyDown') return;
  const key = input.key.toLowerCase(), ctrl = input.control || input.meta;
  let action;
  if (ctrl && key === 't') action = () => input.shift && closed.length ? makeTab(closed.shift()) : makeTab();
  else if (ctrl && key === 'w') action = () => closeTab(active);
  else if (ctrl && (key === 'l' || key === 'k')) action = focusAddress;
  else if (ctrl && key === 'r' || key === 'f5') action = reload;
  else if (input.alt && key === 'left') action = () => moveHistory(-1);
  else if (input.alt && key === 'right') action = () => moveHistory(1);
  else if (ctrl && key === 'tab') action = () => selectTab((active + (input.shift ? -1 : 1) + tabs.length) % tabs.length);
  else if (ctrl && /^[1-9]$/.test(key)) action = () => selectTab(key === '9' ? tabs.length - 1 : Number(key) - 1);
  else if (ctrl && key === 'h') action = () => makeTab('hype://history');
  else if (ctrl && key === 'j') action = () => makeTab('hype://downloads');
  else if (ctrl && key === 'd') action = toggleBookmark;
  else if (key === 'f11') action = () => win.setFullScreen(!win.isFullScreen());
  else if (key === 'escape' && current()?.loading) action = () => { current().view?.webContents.stop(); current().loading = false; publish(); };
  if (action) { event.preventDefault(); action(); }
}
function toggleBookmark() {
  const tab = current(); if (!tab || tab.internal) return;
  const i = data.bookmarks.findIndex(b => b.url === tab.url);
  if (i >= 0) data.bookmarks.splice(i, 1); else data.bookmarks.unshift({ title: tab.title, url: tab.url });
  saveData(); publish();
}
function showMenu() {
  const menu = Menu.buildFromTemplate([
    { label: 'Новая вкладка', accelerator: 'CmdOrCtrl+T', click: () => makeTab() },
    { label: 'История', accelerator: 'CmdOrCtrl+H', click: () => makeTab('hype://history') },
    { label: 'Закладки', click: () => makeTab('hype://bookmarks') },
    { label: 'Загрузки', accelerator: 'CmdOrCtrl+J', click: () => makeTab('hype://downloads') },
    { type: 'separator' }, { label: 'Настройки', click: () => makeTab('hype://settings') },
    { label: 'Полноэкранный режим', accelerator: 'F11', click: () => win.setFullScreen(!win.isFullScreen()) },
    { type: 'separator' }, { label: 'Свернуть окно', click: () => win.minimize() },
    { label: 'Развернуть / восстановить окно', click: () => win.isMaximized() ? win.unmaximize() : win.maximize() },
    { label: 'Закрыть окно', click: () => win.close() }
  ]);
  menu.popup({ window: win });
}
app.whenReady().then(() => {
  data = readData(); Menu.setApplicationMenu(null);
  win = new BrowserWindow({ width: 1280, height: 820, minWidth: 740, minHeight: 480, frame: false,
    backgroundColor: '#101010', title: 'Hype', webPreferences: { preload: path.join(__dirname, 'preload.js') } });
  win.webContents.on('before-input-event', handleKey);
  win.on('resize', layout); win.on('maximize', publish); win.on('unmaximize', publish);
  win.on('closed', () => { for (const t of tabs) t.view?.webContents.close(); win = null; });
  session.defaultSession.on('will-download', (_event, item) => {
    const entry = { title: item.getFilename(), url: item.getURL(), path: '', status: 'Загрузка', time: Date.now() };
    data.downloads.unshift(entry); data.downloads = data.downloads.slice(0, 200);
    item.on('done', (_e, status) => { entry.path = item.getSavePath(); entry.status = status === 'completed' ? 'Готово' : 'Прервано'; saveData(); publish(); });
    saveData(); publish();
  });
  makeTab();
  win.webContents.on('did-finish-load', () => {
    publish();
    if (smokeTest) runSmokeTest();
  });
  win.loadFile(path.join(__dirname, 'index.html'));
});
async function runSmokeTest() {
  try {
    const wait = () => new Promise(resolve => setTimeout(resolve, 400));
    await wait();
    const check = async expression => {
      if (!await win.webContents.executeJavaScript(expression)) throw new Error('Smoke check failed: ' + expression);
    };
    await check("document.querySelector('.hero h1')?.textContent === 'Куда дальше?'");
    await check("['back','forward','reload','bookmark','menu'].every(id => !!document.querySelector('button#' + id + ' svg use[href^=\"#i-\"]'))");
    const image = await win.webContents.capturePage();
    fs.writeFileSync(path.join(require('node:os').tmpdir(), 'hype-smoke.png'), image.toPNG());
    makeTab('hype://settings'); await wait();
    await check("document.querySelector('.panel h1')?.textContent === 'Настройки'");
    closeTab(active); await wait();
    await check("document.querySelectorAll('.tab').length === 1 && !!document.querySelector('.hero')");
    const server = require('node:http').createServer((_request, response) => {
      response.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
      response.end('<title>Тестовая страница</title><h1>Проверка</h1>');
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    const url = `http://127.0.0.1:${server.address().port}/`;
    const tab = makeTab(url);
    await Promise.race([
      require('node:events').once(tab.view.webContents, 'did-finish-load'),
      new Promise((_, reject) => setTimeout(() => reject(new Error('Page load timed out')), 10000))
    ]);
    if (tab.url !== url) throw new Error('Navigation failed');
    toggleBookmark();
    if (!data.bookmarks.some(bookmark => bookmark.url === url)) throw new Error('Bookmark failed');
    navigate(tab, 'hype://newtab'); moveHistory(-1);
    if (tab.url !== url) throw new Error('Back navigation failed');
    server.close();
    console.log('Hype smoke test passed'); app.exit(0);
  } catch (error) { console.error(error); app.exit(1); }
}
ipcMain.on('browser:action', async (_event, action, value) => {
  if (!win) return;
  switch (action) {
    case 'navigate': navigate(current(), value); break;
    case 'new': makeTab(value || 'hype://newtab'); break;
    case 'select': selectTab(Number(value)); break;
    case 'close': closeTab(Number(value)); break;
    case 'back': moveHistory(-1); break;
    case 'forward': moveHistory(1); break;
    case 'reload': if (current()?.loading) current().view?.webContents.stop(); else reload(); break;
    case 'home': navigate(current(), 'hype://newtab'); break;
    case 'bookmark': toggleBookmark(); break;
    case 'menu': showMenu(); break;
    case 'minimize': win.minimize(); break;
    case 'maximize': win.isMaximized() ? win.unmaximize() : win.maximize(); break;
    case 'quit': win.close(); break;
    case 'height': headerHeight = Math.max(80, Math.round(Number(value) || 108)); layout(); break;
    case 'settings':
      if (value && ['theme', 'accent', 'wallpaper'].includes(value.key)) { data[value.key] = value.value; saveData(); publish(); } break;
    case 'choose-wallpaper': {
      const result = await dialog.showOpenDialog(win, { title: 'Выберите фон новой вкладки', properties: ['openFile'],
        filters: [{ name: 'Изображения', extensions: ['png', 'jpg', 'jpeg', 'webp', 'gif', 'bmp'] }] });
      if (!result.canceled && result.filePaths[0]) {
        try {
          const folder = app.getPath('userData'); fs.mkdirSync(folder, { recursive: true });
          const target = path.join(folder, 'wallpaper' + path.extname(result.filePaths[0]).toLowerCase());
          fs.copyFileSync(result.filePaths[0], target);
          data.wallpaperFile = require('node:url').pathToFileURL(target).href + '?v=' + Date.now();
          data.wallpaper = 'custom'; saveData(); publish();
        } catch (error) { dialog.showErrorBox('Не удалось установить фон', error.message); }
      }
      break;
    }
    case 'remove':
      if (value && ['bookmarks', 'history', 'shortcuts', 'downloads'].includes(value.list)) { data[value.list].splice(Number(value.index), 1); saveData(); publish(); } break;
    case 'clear-history': data.history = []; saveData(); publish(); break;
    case 'shortcut':
      if (value && value.title && value.url) { data.shortcuts.push({ title: String(value.title).slice(0, 32), url: normalize(value.url) }); saveData(); publish(); } break;
    case 'open-download': {
      const entry = data.downloads[Number(value)]; if (entry?.path) shell.showItemInFolder(entry.path); break;
    }
  }
});
app.on('window-all-closed', () => app.quit());
