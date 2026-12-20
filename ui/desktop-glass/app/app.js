(function () {
  'use strict';
  var state = { server: '', servers: [], folder: '', privacy: false, configFound: true };
  var scan = { users: [], chars: [] };
  var pending = {}, seq = 1;
  var toastTimer = 0;

  function eb(cmd, data) {
    return new Promise(function (resolve, reject) {
      var id = seq++;
      pending[id] = { resolve: resolve, reject: reject };
      try { parent.postMessage({ eb: 1, id: id, cmd: cmd, data: data || {} }, '*'); }
      catch (e) { delete pending[id]; reject(e); return; }
      setTimeout(function () { if (pending[id]) { delete pending[id]; reject(new Error('宿主无响应')); } }, 8000);
    });
  }
  window.addEventListener('message', function (e) {
    var d = e.data;
    if (!d || d.eb !== 1 || !d.id) return;
    var p = pending[d.id];
    if (!p) return;
    delete pending[d.id];
    if (d.ok) p.resolve(d.result || {}); else p.reject(new Error(d.error || '调用失败'));
  });

  function $(id) { return document.getElementById(id); }
  function el(tag, cls, text) {
    var e = document.createElement(tag);
    if (cls) e.className = cls;
    if (text !== undefined && text !== null) e.textContent = text;
    return e;
  }
  function maskId(id) {
    id = id || '';
    if (!state.privacy) return id;
    if (id.length <= 4) return new Array(id.length + 1).join('*');
    return id.slice(0, 4) + new Array(id.length - 3).join('*');
  }
  function maskText(t) {
    t = t || '';
    if (!state.privacy) return t;
    return Array.from(t).map(function () { return '*'; }).join('');
  }
  function toast(msg) {
    var box = $('toast');
    box.textContent = msg;
    box.hidden = false;
    clearTimeout(toastTimer);
    toastTimer = setTimeout(function () { box.hidden = true; }, 2600);
  }
  function actionCell() {
    var cell = el('td', 'actions');
    var b1 = el('button', 'row-btn', '备份');
    var b2 = el('button', 'row-btn', '同步');
    function noop(label) { return function () { toast('PoC 阶段暂只展示界面：「' + label + '」待迁移'); }; }
    b1.addEventListener('click', noop('备份'));
    b2.addEventListener('click', noop('同步'));
    cell.appendChild(b1);
    cell.appendChild(b2);
    return cell;
  }
  function renderTables() {
    var ub = $('userRows'), cb = $('charRows');
    ub.innerHTML = ''; cb.innerHTML = '';
    $('userCount').textContent = '(' + scan.users.length + '个文件)';
    $('charCount').textContent = '(' + scan.chars.length + '个文件)';

    if (!scan.users.length) {
      var tr = el('tr'), td = el('td', 'empty', '未找到用户配置文件');
      td.colSpan = 3; tr.appendChild(td); ub.appendChild(tr);
    } else {
      scan.users.forEach(function (u) {
        var tr = el('tr');
        var remark = (u.remark || '').trim();
        var label = remark ? (maskText(remark) + ' (' + maskId(u.id) + ')') : maskId(u.id);
        tr.appendChild(el('td', '', label));
        tr.appendChild(el('td', 'time', u.time));
        tr.appendChild(actionCell());
        ub.appendChild(tr);
      });
    }

    if (!scan.chars.length) {
      var tr2 = el('tr'), td2 = el('td', 'empty', '未找到角色配置文件');
      td2.colSpan = 4; tr2.appendChild(td2); cb.appendChild(tr2);
    } else {
      scan.chars.forEach(function (c) {
        var tr = el('tr');
        tr.appendChild(el('td', '', maskText(c.name)));
        tr.appendChild(el('td', '', maskId(c.id)));
        tr.appendChild(el('td', 'time', c.time));
        tr.appendChild(actionCell());
        cb.appendChild(tr);
      });
    }
  }
  function renderStatus(map) {
    var box = $('statusList');
    box.innerHTML = '';
    ['曙光服', '晨曦服', '国际服'].forEach(function (name) {
      var row = el('div', 'status-row');
      row.appendChild(el('span', 'dg-muted', name));
      var v = map ? map[name] : -1;
      row.appendChild(el('span', '', (typeof v === 'number' && v >= 0) ? (v + ' 人') : '—'));
      box.appendChild(row);
    });
  }
  function updateButtons() {
    $('btnPrivacy').textContent = '隐私模式：' + (state.privacy ? '开' : '关');
  }
  function updateThemeLabel() {
    var dg = window.DesktopGlass;
    var dark = dg && dg.state && dg.state.theme === 'dark';
    $('btnTheme').textContent = dark ? '日间模式' : '夜间模式';
  }
  function fillServers() {
    var sel = $('serverSelect');
    sel.innerHTML = '';
    (state.servers || []).forEach(function (name) {
      var opt = document.createElement('option');
      opt.value = name; opt.textContent = name;
      sel.appendChild(opt);
    });
    if (state.server) sel.value = state.server;
    sel.addEventListener('change', function () {
      toast('PoC 阶段仅展示：切换服务器（' + sel.value + '）待迁移');
    });
  }
  function init() {
    $('btnOpenFolder').addEventListener('click', function () {
      eb('openFolder').catch(function (e) { toast('打开失败：' + e.message); });
    });
    $('btnQuickCover').addEventListener('click', function () {
      toast('PoC 阶段只读，未接入写操作（快捷覆盖待迁移）');
    });
    $('btnPrivacy').addEventListener('click', function () {
      state.privacy = !state.privacy;
      updateButtons();
      renderTables();
    });
    $('btnTheme').addEventListener('click', function () {
      var dg = window.DesktopGlass;
      if (!dg || !dg.state) { toast('外观控制不可用'); return; }
      dg.set('theme', dg.state.theme === 'dark' ? 'light' : 'dark');
    });
    window.addEventListener('desktopglasschange', updateThemeLabel);
    Array.prototype.forEach.call(document.querySelectorAll('#nav .nav-item[data-page]'), function (btn) {
      if (btn.dataset.page === 'sync') return;
      btn.addEventListener('click', function () {
        toast('「' + btn.textContent + '」页面待迁移到新 UI（PoC 阶段）');
      });
    });

    eb('state').then(function (s) {
      state = Object.assign(state, s || {});
      if (!state.configFound) {
        $('folderPath').textContent = '未找到 evesync_config.json（请把程序放到 EVE BOX 目录，或设置环境变量 EVEBOX_CONFIG_DIR）';
      } else {
        $('folderPath').textContent = '配置目录：' + (state.folder || '（未配置）');
      }
      fillServers();
      updateButtons();
      updateThemeLabel();
      return eb('scan');
    }).then(function (sc) {
      scan = sc || { users: [], chars: [] };
      renderTables();
      return eb('status');
    }).then(function (st) {
      renderStatus(st);
    }).catch(function (e) {
      $('folderPath').textContent = '宿主桥不可用：' + (e && e.message ? e.message : e);
    });
  }
  init();
})();
