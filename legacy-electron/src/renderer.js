const $ = id => document.getElementById(id);
document.querySelectorAll('.sprites symbol').forEach(symbol => { symbol.id = 'i-' + symbol.id; });
const icon = name => `<svg class="ico" aria-hidden="true"><use href="#i-${name}"></use></svg>`;
const act = (name, value) => window.hype.action(name, value);
const esc = value => String(value ?? '').replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const palettes = { graphite: ['#bdbdbd','189,189,189'], violet: ['#a78bfa','167,139,250'], blue: ['#66b8ff','102,184,255'], mint: ['#66dbad','102,219,173'], rose: ['#ff8bad','255,139,173'] };
let state, lastPage = '', addressFocused = false;
for (const [id, name] of Object.entries({newTab:'plus',back:'back',forward:'forward',reload:'reload',bookmark:'star',menu:'more'})) $(id).innerHTML = icon(name);
for (const [id, action] of Object.entries({newTab:'new',back:'back',forward:'forward',reload:'reload',bookmark:'bookmark',menu:'menu'})) $(id).onclick = () => act(action);
$('addressForm').onsubmit = e => { e.preventDefault(); act('navigate', $('address').value); $('address').blur(); };
$('address').onfocus = () => { addressFocused = true; const tab=state?.tabs[state.active]; if (tab && !tab.internal) $('address').value=tab.url; $('address').select(); };
$('address').onblur = () => { addressFocused = false; updateAddress(); };
window.hype.onFocusAddress(() => { $('address').focus(); $('address').select(); });
function updateAddress() {
  if (!state || addressFocused) return;
  const t=state.tabs[state.active];
  let display='';
  if (t && !t.internal) { try { display=new URL(t.url).hostname; } catch { display=t.url; } }
  $('address').value=display;
}
function theme(data) {
  const root = document.documentElement, [color, rgb] = palettes[data.accent] || palettes.graphite;
  root.style.setProperty('--accent', color); root.style.setProperty('--rgb', rgb);
  const light = data.theme === 'light';
  const colors = light ? {'--bg':'#f1f1f1','--chrome':'#fafafa','--raised':'#e3e3e3','--line':'#d8d8d8','--text':'#171717','--muted':'#656565','--surface':'#ffffff','--page':'#f7f7f7'} : {'--bg':'#080808','--chrome':'#0a0a0a','--raised':'#252525','--line':'#303030','--text':'#f1f1f1','--muted':'#a3a3a3','--surface':'#1d1d1d','--page':'#101010'};
  for (const [key, value] of Object.entries(colors)) root.style.setProperty(key, value);
}
function siteIcon(s) {
  const u = s.url.toLowerCase();
  if (u.includes('google.')) return '<span class="site-icon">G</span>';
  if (u.includes('youtube.')) return '<span class="site-icon">▶</span>';
  if (u.includes('wikipedia.')) return '<span class="site-icon" style="font-family:Georgia">W</span>';
  if (u.includes('github.')) return '<span class="site-icon">GH</span>';
  return `<span class="site-icon">${esc(s.title.slice(0,1).toUpperCase())}</span>`;
}
function drawOrbit() {
  const c = $('orbit'); if (!c) return;
  const ctx = c.getContext('2d'); const w = c.width, h = c.height;
  const rgb = (palettes[state.data.accent] || palettes.violet)[1];
  function point(u, v) {
    let x = (255 + 72*Math.cos(v))*Math.cos(u), y = (255 + 72*Math.cos(v))*Math.sin(u), z = 72*Math.sin(v);
    const yy = y*Math.cos(1.05)-z*Math.sin(1.05), zz = y*Math.sin(1.05)+z*Math.cos(1.05);
    const xx = x*Math.cos(-.57)-yy*Math.sin(-.57), y2 = x*Math.sin(-.57)+yy*Math.cos(-.57);
    const p = 900/(900+zz*.45); return [w/2+xx*p, h/2+y2*p];
  }
  ctx.clearRect(0,0,w,h); ctx.lineWidth = 1;
  for (let i=0;i<105;i++) {
    const v = i/105*Math.PI*2; ctx.beginPath();
    for (let j=0;j<=240;j++) { const p=point(j/240*Math.PI*2,v); j ? ctx.lineTo(...p) : ctx.moveTo(...p); }
    ctx.strokeStyle = `rgba(${rgb},${.20 + .43*(.5+.5*Math.cos(v))})`; ctx.stroke();
  }
  for (let i=0;i<125;i++) {
    const u=i/125*Math.PI*2; ctx.beginPath();
    for (let j=0;j<=48;j++) { const p=point(u,j/48*Math.PI*2); j ? ctx.lineTo(...p) : ctx.moveTo(...p); }
    ctx.strokeStyle = `rgba(${rgb},.15)`; ctx.stroke();
  }
}
function newtab() {
  const d = state.data;
  $('content').innerHTML = `<section class="newtab" data-wall="${esc(d.wallpaper)}"><canvas id="orbit" width="840" height="680"></canvas>
    <div class="newtab-top"><button class="custom" id="customize">${icon('sliders')} Настроить</button></div>
    <div class="hero"><h1>Куда дальше?</h1>
    <form class="searchbox" id="heroSearch">${icon('search')}<input placeholder="Поиск в интернете" autocomplete="off"></form>
    <div class="quick-title">Быстрый доступ</div><div class="shortcuts">${d.shortcuts.map((s,i)=>`<button class="shortcut" data-short="${i}">${siteIcon(s)}<span>${esc(s.title)}</span></button>`).join('')}<button class="shortcut" id="addShort"><span class="site-icon">${icon('plus')}</span><span>Добавить</span></button></div></div></section>`;
  if (d.wallpaper === 'custom' && d.wallpaperFile) document.querySelector('.newtab').style.backgroundImage = `linear-gradient(#100d2580,#100d2580), url("${d.wallpaperFile}")`;
  drawOrbit(); $('customize').onclick = () => act('new','hype://settings');
  $('heroSearch').onsubmit = e => { e.preventDefault(); act('navigate',e.target.querySelector('input').value); };
  document.querySelectorAll('[data-short]').forEach(b => {
    b.onclick = () => act('navigate',d.shortcuts[+b.dataset.short].url);
    b.oncontextmenu = e => { e.preventDefault(); removeShortcut(+b.dataset.short); };
  });
  $('addShort').onclick = addShortcut;
}
function removeShortcut(index) {
  const dialog = document.createElement('dialog'); dialog.className='dialog';
  dialog.innerHTML = `<h2>Удалить ярлык?</h2><p>${esc(state.data.shortcuts[index].title)}</p><div class="choices"><button class="plainbtn">Отмена</button><button class="plainbtn">Удалить</button></div>`;
  $('content').append(dialog); const buttons=dialog.querySelectorAll('button');
  buttons[0].onclick=()=>dialog.close(); buttons[1].onclick=()=>{act('remove',{list:'shortcuts',index});dialog.close();};
  dialog.onclose=()=>dialog.remove(); dialog.showModal();
}
function addShortcut() {
  const dialog = document.createElement('dialog'); dialog.className='dialog';
  dialog.innerHTML = `<form><h2>Новый ярлык</h2><input name="title" required placeholder="Название"><input name="url" required placeholder="Адрес сайта"><div class="choices"><button type="button" class="plainbtn">Отмена</button><button class="plainbtn">Добавить</button></div></form>`;
  $('content').append(dialog); dialog.querySelector('button').onclick = () => dialog.close();
  dialog.querySelector('form').onsubmit = e => { e.preventDefault(); const f = new FormData(e.target); act('shortcut',{title:f.get('title'),url:f.get('url')}); dialog.close(); };
  dialog.onclose = () => dialog.remove(); dialog.showModal();
}
function settings() {
  const d = state.data;
  const choices = (key, values) => values.map(([v,label])=>`<button class="choice ${d[key]===v?'selected':''}" data-setting="${key}" data-value="${v}">${label}</button>`).join('');
  $('content').innerHTML = `<section class="panel"><h1>Настройки</h1><p class="sub">Внешний вид Hype</p>
  <div class="card"><h2>Тема</h2><div class="choices">${choices('theme',[['dark','Тёмная'],['light','Светлая']])}</div></div>
  <div class="card"><h2>Цвет акцента</h2><div class="choices">${Object.entries(palettes).map(([k,v])=>`<button title="${({graphite:'Графитовый',violet:'Фиолетовый',blue:'Голубой',mint:'Мятный',rose:'Розовый'})[k]}" class="swatch ${d.accent===k?'selected':''}" style="background:${v[0]}" data-setting="accent" data-value="${k}"></button>`).join('')}</div></div>
  <div class="card"><h2>Фон новой вкладки</h2><div class="choices">${choices('wallpaper',[['orbit','Орбита'],['gradient','Градиент'],['solid','Однотонный']])}<button class="choice ${d.wallpaper==='custom'?'selected':''}" id="chooseWallpaper">Своё изображение</button></div></div></section>`;
  $('chooseWallpaper').onclick=()=>act('choose-wallpaper');
  document.querySelectorAll('[data-setting]').forEach(b=>b.onclick=()=>act('settings',{key:b.dataset.setting,value:b.dataset.value}));
}
function listPage(name) {
  const d=state.data, labels={history:'История',bookmarks:'Закладки',downloads:'Загрузки'}, list=d[name];
  $('content').innerHTML = `<section class="panel"><h1>${labels[name]}</h1><p class="sub">${list.length ? 'Сохранённые записи' : 'Здесь пока ничего нет'}</p>
  ${name==='history' && list.length ? '<button id="clearHistory" class="plainbtn">Очистить историю</button>':''}
  <div class="card">${list.map((v,i)=>`<div class="row"><a href="#" data-open="${i}">${esc(v.title || v.url)}</a><small>${esc(v.status || '')}</small><button class="icon" data-remove="${i}" title="Удалить">${icon('close')}</button></div>`).join('') || 'Нет записей'}</div></section>`;
  if ($('clearHistory')) $('clearHistory').onclick=()=>act('clear-history');
  document.querySelectorAll('[data-open]').forEach(b=>b.onclick=e=>{e.preventDefault(); const v=list[+b.dataset.open]; name==='downloads' ? act('open-download',+b.dataset.open) : act('navigate',v.url);});
  document.querySelectorAll('[data-remove]').forEach(b=>b.onclick=()=>act('remove',{list:name,index:+b.dataset.remove}));
}
window.hype.onState(s => {
  state=s; theme(s.data); const tab=s.tabs[s.active]; if (!tab) return;
  $('tabs').innerHTML=s.tabs.map((t,i)=>`<div class="tab ${i===s.active?'active':''}" data-tab="${i}" title="${esc(t.title)}"><span class="tab-icon">${t.favicon ? `<img src="${esc(t.favicon)}" alt="">` : icon('globe')}</span><span class="tab-title">${esc(t.title)}</span><button class="tab-close" data-close="${i}" title="Закрыть">${icon('close')}</button></div>`).join('');
  document.querySelectorAll('[data-tab]').forEach(b=>b.onclick=()=>act('select',+b.dataset.tab));
  document.querySelectorAll('[data-close]').forEach(b=>b.onclick=e=>{e.stopPropagation();act('close',+b.dataset.close);});
  $('back').disabled=!s.canBack; $('forward').disabled=!s.canForward; $('bookmark').disabled=tab.internal;
  $('bookmark').classList.toggle('saved',s.data.bookmarks.some(b=>b.url===tab.url));
  $('reload').innerHTML=icon(tab.loading?'close':'reload'); updateAddress();
  const key=tab.internal ? tab.url+JSON.stringify(s.data) : 'external';
  if (key!==lastPage) {
    lastPage=key;
    if (tab.internal) { const page=tab.url.split('//')[1]; if(page==='newtab') newtab(); else if(page==='settings') settings(); else listPage(page); }
    else $('content').innerHTML='';
  }
});
new ResizeObserver(()=>act('height',$('chrome').getBoundingClientRect().height)).observe($('chrome'));
