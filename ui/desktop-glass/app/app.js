(function () {
  'use strict';
  var state = { server: '', servers: [], folder: '', privacy: false, configFound: true };
  var scan = { users: [], chars: [] };
  var backups = [];
  var currentPage = 'sync';
  var pending = {}, seq = 1, toastTimer = 0;

  function eb(cmd, data, timeoutMs) {
    return new Promise(function (resolve, reject) {
      var id = seq++;
      pending[id] = { resolve: resolve, reject: reject };
      try { parent.postMessage({ eb: 1, id: id, cmd: cmd, data: data || {} }, '*'); }
      catch (e) { delete pending[id]; reject(e); return; }
      setTimeout(function () { if (pending[id]) { delete pending[id]; reject(new Error('宿主无响应')); } }, timeoutMs || 8000);
    });
  }
  window.addEventListener('message', function (e) {
    var d = e.data;
    if (!d || d.eb !== 1) return;
    if (d.event === 'charNames') {
      var r = d.result || {};
      if (scan && r.folder && scan.folder === r.folder) {
        (scan.chars || []).forEach(function (c) {
          if (r.names && r.names[c.id]) c.name = r.names[c.id];
          else if (r.failed && r.failed.indexOf(c.id) >= 0 && (!c.name || c.name === '查询中...')) c.name = c.id;
        });
        if (currentPage === 'sync') renderTables();
      } else if (state.folder && r.folder === state.folder) {
        refreshSync();
      }
      return;
    }
    if (!d.id) return;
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
  function confirmDialog(title, text, okText) {
    return new Promise(function (resolve) {
      var mask = el('div', 'modal-mask');
      var dlg = el('div', 'dg-dialog modal');
      dlg.appendChild(el('div', 'modal-title', title));
      dlg.appendChild(el('div', 'modal-text', text));
      var row = el('div', 'modal-actions');
      var cancel = el('button', 'dg-chip', '取消');
      var ok = el('button', 'dg-action', okText || '确定');
      cancel.addEventListener('click', function () { mask.remove(); resolve(false); });
      ok.addEventListener('click', function () { mask.remove(); resolve(true); });
      row.appendChild(cancel);
      row.appendChild(ok);
      dlg.appendChild(row);
      mask.appendChild(dlg);
      document.body.appendChild(mask);
    });
  }

  // ==================== 配置同步 ====================
  function actionCell(fileName, kind, item) {
    var cell = el('td', 'actions');
    var b1 = el('button', 'row-btn', '备份');
    var b2 = el('button', 'row-btn', '同步');
    b1.addEventListener('click', function () {
      b1.disabled = true;
      eb('backupSingleFile', { fileName: fileName }, 120000).then(function (res) {
        toast('备份完成：' + (res.name || ''));
        if (currentPage === 'backup') loadBackupList();
      }).catch(function (e) { toast('备份失败：' + e.message); }).then(function () { b1.disabled = false; });
    });
    b2.addEventListener('click', function () { openSyncDialog(kind, item); });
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
        var labelTd = el('td');
        if (state.privacy) {
          labelTd.appendChild(el('span', '', remark ? (maskText(remark) + ' (' + maskId(u.id) + ')') : maskId(u.id)));
        } else {
          var labelSpan = el('span', 'remark-text', remark ? (remark + ' (' + u.id + ')') : u.id);
          labelSpan.title = '点击编辑用户备注';
          labelSpan.addEventListener('click', function () { editUserRemark(labelTd, u); });
          labelTd.appendChild(labelSpan);
        }
        tr.appendChild(labelTd);
        tr.appendChild(el('td', 'time', u.time));
        tr.appendChild(actionCell(u.fileName, 'user', u));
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
        tr.appendChild(actionCell(c.fileName, 'char', c));
        cb.appendChild(tr);
      });
    }
  }

  // ==================== 备份管理 ====================
  function backupLabel(b) {
    if (b.kind === 'user') {
      var remark = (b.targetRemark || '').trim();
      var namePart = remark ? (maskText(remark) + ' (' + maskId(b.targetId) + ')') : ('用户 ' + maskId(b.targetId));
      return '📄 ' + namePart;
    }
    if (b.kind === 'char') {
      var n = (b.targetName || '').trim();
      return '📄 ' + (n ? maskText(n) : ('角色 ' + maskId(b.targetId)));
    }
    if (b.kind === 'folder') return '📁 ' + b.name;
    return '📄 ' + b.name;
  }
  function cellButton(text, handler) {
    var td = el('td');
    var btn = el('button', 'row-btn', text);
    btn.addEventListener('click', handler);
    td.appendChild(btn);
    return td;
  }
  function renderRemarkCell(td, b) {
    td.innerHTML = '';
    var remark = b.remark || '';
    if (state.privacy) {
      td.appendChild(el('span', remark ? '' : 'dg-muted', remark ? maskText(remark) : '—'));
      return;
    }
    if (!remark) {
      var add = el('button', 'row-btn', '添加备注');
      add.addEventListener('click', function () { editRemark(td, b); });
      td.appendChild(add);
      return;
    }
    var span = el('span', 'remark-text', remark);
    span.title = '点击编辑备注';
    span.addEventListener('click', function () { editRemark(td, b); });
    td.appendChild(span);
  }
  function editRemark(td, b) {
    td.innerHTML = '';
    var input = document.createElement('input');
    input.className = 'remark-input';
    input.value = b.remark || '';
    input.maxLength = 80;
    td.appendChild(input);
    input.focus();
    input.select();
    var done = false;
    function finish(save) {
      if (done) return;
      done = true;
      var val = save ? input.value.trim() : (b.remark || '');
      if (save && val !== (b.remark || '')) {
        eb('saveBackupRemark', { name: b.name, remark: val }).then(function (res) {
          b.remark = res.remark || val;
          renderRemarkCell(td, b);
          toast('备注已保存');
        }).catch(function (e) {
          toast('保存备注失败：' + e.message);
          renderRemarkCell(td, b);
        });
      } else {
        renderRemarkCell(td, b);
      }
    }
    input.addEventListener('keydown', function (e) {
      if (e.key === 'Enter') { e.preventDefault(); finish(true); }
      else if (e.key === 'Escape') { finish(false); }
    });
    input.addEventListener('blur', function () { finish(true); });
  }
  function renderBackupTable() {
    var body = $('backupRows');
    body.innerHTML = '';
    $('backupCount').textContent = '(' + backups.length + '个备份)';
    if (!backups.length) {
      var tr = el('tr'), td = el('td', 'empty', '暂无备份');
      td.colSpan = 6; tr.appendChild(td); body.appendChild(tr);
      return;
    }
    backups.forEach(function (b) {
      var tr = el('tr');
      tr.appendChild(el('td', '', backupLabel(b)));
      var remarkTd = el('td', 'remark-cell');
      renderRemarkCell(remarkTd, b);
      tr.appendChild(remarkTd);
      tr.appendChild(el('td', 'time', b.time));
      tr.appendChild(cellButton('显示', function () {
        eb('showBackup', { name: b.name }).catch(function (e) { toast(e.message); });
      }));
      tr.appendChild(cellButton('还原', function () { restoreBackup(b); }));
      tr.appendChild(cellButton('删除', function () { deleteBackup(b); }));
      body.appendChild(tr);
    });
  }
  function loadBackupList() {
    return eb('backupList').then(function (res) {
      backups = res.backups || [];
      $('backupPath').textContent = '备份目录：' + (res.backupPath || '');
      renderBackupTable();
    }).catch(function (e) { toast('读取备份列表失败：' + e.message); });
  }
  function backupNow() {
    var btn = $('btnBackupNow');
    btn.disabled = true;
    toast('正在备份当前配置…');
    eb('backupNow', {}, 120000).then(function (res) {
      toast('备份完成：' + (res.name || ''));
      return loadBackupList();
    }).catch(function (e) { toast('备份失败：' + e.message); }).then(function () { btn.disabled = false; });
  }
  function deleteAllBackups() {
    confirmDialog('确认删除', '确定要删除所有历史备份文件吗？\n\n文件会送进回收站，可随时还原。', '全部删除').then(function (ok) {
      if (!ok) return;
      toast('正在删除…');
      eb('deleteAllBackups', {}, 120000).then(function (res) {
        toast('已删除 ' + (res.deleted || 0) + ' 个备份');
        return loadBackupList();
      }).catch(function (e) { toast('删除失败：' + e.message); });
    });
  }
  function restoreBackup(b) {
    confirmDialog('确认还原', '确定要从备份还原吗？\n\n备份: ' + backupLabel(b) + '\n目标: ' + (state.folder || '当前配置目录'), '还原').then(function (ok) {
      if (!ok) return;
      toast('正在还原…');
      eb('restoreBackup', { name: b.name }, 120000).then(function (res) {
        if (res.needCloseClient) {
          confirmDialog('检测到 EVE 客户端正在运行', '还原整个文件夹备份会覆盖配置，客户端运行中可能写入失败。\n\n是否一键关闭所有 EVE 客户端并继续还原？', '关闭并还原').then(function (ok2) {
            if (!ok2) return;
            toast('正在关闭客户端并还原…');
            eb('restoreBackup', { name: b.name, force: true }, 120000).then(function () { toast('还原完成'); })
              .catch(function (e) { toast('还原失败：' + e.message); });
          });
          return;
        }
        toast('还原完成');
      }).catch(function (e) { toast('还原失败：' + e.message); });
    });
  }
  function deleteBackup(b) {
    confirmDialog('确认删除', '确定要删除备份: ' + backupLabel(b) + '？\n\n文件会送进回收站，可随时还原。', '删除').then(function (ok) {
      if (!ok) return;
      eb('deleteBackup', { name: b.name }, 60000).then(function () {
        toast('已移入回收站');
        return loadBackupList();
      }).catch(function (e) { toast('删除失败：' + e.message); });
    });
  }

  // ==================== 导航与状态 ====================
  function switchPage(page) {
    var pages = ['sync', 'backup', 'scheme', 'tools', 'help', 'logs', 'update'];
    if (pages.indexOf(page) < 0) return;
    currentPage = page;
    Array.prototype.forEach.call(document.querySelectorAll('#nav .nav-item[data-page]'), function (b) {
      b.classList.toggle('active', b.dataset.page === page);
    });
    pages.forEach(function (p) { $('page-' + p).hidden = p !== page; });
    if (page === 'sync') renderTables();
    else if (page === 'backup') loadBackupList();
    else if (page === 'scheme') loadSchemes();
    else if (page === 'tools') switchTool(currentTool);
    else if (page === 'help') loadHelp();
    else if (page === 'logs') loadLogs();
    else if (page === 'update') loadUpdate();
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
    sel.addEventListener('change', function () { switchServerTo(sel.value); });
  }
  function init() {
    $('btnOpenFolder').addEventListener('click', function () {
      eb('openFolder').catch(function (e) { toast('打开失败：' + e.message); });
    });
    $('btnSelectFolder').addEventListener('click', function () {
      eb('pickFolder', { title: '选择 EVE 配置文件夹（settings_Default）' }, 600000).then(function (p) {
        if (!p || !p.path) return;
        return eb('setConfigFolder', { path: p.path, server: $('serverSelect').value }).then(function (r) {
          state.folder = r.folder;
          toast('已切换配置文件夹');
          refreshSync();
        });
      }).catch(function (e) { toast('选择失败：' + e.message); });
    });
    $('btnRefreshNames').addEventListener('click', function () {
      var btn = this;
      if (btn.disabled) return;
      btn.disabled = true;
      var oldText = btn.textContent;
      btn.textContent = '查询中…';
      eb('refreshCharNames', {}, 120000).then(function (r) {
        r = r || {};
        var names = r.names || {}, failed = r.failed || [];
        if (r.folder && scan.folder && r.folder !== scan.folder) { refreshSync(); }
        (scan.chars || []).forEach(function (c) {
          if (names[c.id]) c.name = names[c.id];
          else if (failed.indexOf(c.id) >= 0 && (!c.name || c.name === '查询中...')) c.name = c.id;
        });
        renderTables();
        var okCount = Object.keys(names).length;
        toast('角色名已强制刷新：成功 ' + okCount + ' 个' + (failed.length ? '，失败 ' + failed.length + ' 个' : ''));
      }).catch(function (e) { toast('刷新角色名失败：' + e.message); })
        .then(function () { btn.disabled = false; btn.textContent = oldText; });
    });
    $('btnQuickCover').addEventListener('click', function () {
      confirmDialog('确认覆盖', '确定要执行快捷覆盖吗？\n\n将用当前最新的配置文件覆盖所有其他配置文件。\n建议先点击「备份当前配置」进行备份。', '覆盖').then(function (ok) {
        if (!ok) return;
        toast('正在覆盖…');
        callGuarded('syncAll', {}, '快捷覆盖会覆盖其他配置文件。').then(function (r) {
          if (!r) return;
          toast(r.message || '完整覆盖完成！');
          refreshSync();
        }).catch(function (e) { toast('覆盖失败：' + e.message); });
      });
    });
    $('btnPrivacy').addEventListener('click', function () {
      state.privacy = !state.privacy;
      updateButtons();
      renderTables();
      if (currentPage === 'backup') renderBackupTable();
      eb('savePrivacy', { enabled: state.privacy }).catch(function () {});
    });
    $('btnTheme').addEventListener('click', function () {
      var dg = window.DesktopGlass;
      if (!dg || !dg.state) { toast('外观控制不可用'); return; }
      dg.set('theme', dg.state.theme === 'dark' ? 'light' : 'dark');
    });
    window.addEventListener('desktopglasschange', updateThemeLabel);

    Array.prototype.forEach.call(document.querySelectorAll('#nav .nav-item[data-page]'), function (btn) {
      btn.addEventListener('click', function () { switchPage(btn.dataset.page); });
    });
    $('btnBackupNow').addEventListener('click', backupNow);
    $('btnDeleteAllBackups').addEventListener('click', deleteAllBackups);
    initExtra();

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

  // ==================== 其余页面 ====================
  var schemeList = [], helpLoaded = false, updateInfo = null, shipTagEnabled = false;
  var currentTool = 'chat';
  var TEMPLATE_MODULES = { cfgimport: 'ConfigSchemeImport', planting: 'PlantingTemplate', fitting: 'FittingPlan', overview: 'OverviewTemplate' };

  function callGuarded(cmd, baseData, extraMsg) {
    function call(force) { return eb(cmd, Object.assign({}, baseData, { force: !!force }), 180000); }
    return call(false).then(function (res) {
      if (res && res.needCloseClient) {
        return confirmDialog('检测到 EVE 客户端正在运行', (extraMsg ? extraMsg + '\n\n' : '') + '是否一键关闭所有 EVE 客户端并继续？', '关闭并继续').then(function (ok) {
          return ok ? call(true) : null;
        });
      }
      return res;
    });
  }
  function inputDialog(title, text, placeholder) {
    return new Promise(function (resolve) {
      var mask = el('div', 'modal-mask');
      var dlg = el('div', 'dg-dialog modal');
      dlg.appendChild(el('div', 'modal-title', title));
      if (text) dlg.appendChild(el('div', 'modal-text', text));
      var input = document.createElement('input');
      input.className = 'modal-input';
      input.placeholder = placeholder || '';
      dlg.appendChild(input);
      var row = el('div', 'modal-actions');
      var cancel = el('button', 'dg-chip', '取消');
      var ok = el('button', 'dg-action', '确定');
      cancel.addEventListener('click', function () { mask.remove(); resolve(''); });
      ok.addEventListener('click', function () { var v = input.value.trim(); mask.remove(); resolve(v); });
      input.addEventListener('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); ok.click(); } });
      row.appendChild(cancel); row.appendChild(ok);
      dlg.appendChild(row); mask.appendChild(dlg);
      document.body.appendChild(mask); input.focus();
    });
  }
  function openUrl(url) { eb('openUrl', { url: url }).catch(function (e) { toast('打开失败：' + e.message); }); }

  // ----- 配置方案管理 -----
  function loadSchemes() {
    return eb('schemeList').then(function (res) { schemeList = res.schemes || []; renderSchemes(); })
      .catch(function (e) { toast('读取方案失败：' + e.message); });
  }
  function renderSchemes() {
    var body = $('schemeRows'); body.innerHTML = '';
    $('schemeCount').textContent = '(' + schemeList.length + '个方案)';
    $('schemeParent').textContent = '当前配置文件夹：' + (state.folder || '（未配置）');
    if (!schemeList.length) {
      var tr = el('tr'), td = el('td', 'empty', '暂无配置方案'); td.colSpan = 8; tr.appendChild(td); body.appendChild(tr); return;
    }
    schemeList.forEach(function (s) {
      var tr = el('tr');
      tr.appendChild(el('td', '', s.name));
      tr.appendChild(el('td', 'time', s.lastUsed || '从未'));
      tr.appendChild(cellButton('切换', function () { schemeSwitch(s); }));
      tr.appendChild(cellButton('更新', function () { schemeUpdate(s); }));
      tr.appendChild(cellButton('备份', function () { schemeBackup(s); }));
      tr.appendChild(cellButton('还原', function () { schemeRestore(s); }));
      tr.appendChild(cellButton('移除', function () { schemeRemove(s); }));
      tr.appendChild(cellButton('打开', function () { eb('schemeShow', { id: s.id }).catch(function (e) { toast(e.message); }); }));
      body.appendChild(tr);
    });
  }
  function schemeSwitch(s) {
    confirmDialog('确认切换', '确定将 [' + s.name + '] 切换到父文件夹吗？\n\n此操作将用方案文件覆盖当前配置。', '切换').then(function (ok) {
      if (!ok) return;
      toast('正在切换…');
      callGuarded('schemeSwitch', { id: s.id }, '切换方案会覆盖当前配置。').then(function (r) {
        if (!r) return;
        toast('切换完成：' + r.name);
        return loadSchemes();
      }).catch(function (e) { toast('切换失败：' + e.message); });
    });
  }
  function schemeUpdate(s) {
    confirmDialog('确认更新', '将父文件夹配置更新到 [' + s.name + ']？', '更新').then(function (ok) {
      if (!ok) return;
      toast('正在更新…');
      callGuarded('schemeUpdate', { id: s.id }, '更新方案会写入方案文件夹。').then(function (r) {
        if (!r) return;
        toast('更新完成：' + r.name);
        return loadSchemes();
      }).catch(function (e) { toast('更新失败：' + e.message); });
    });
  }
  function schemeBackup(s) {
    toast('正在备份方案…');
    eb('schemeBackup', { id: s.id }, 120000).then(function (r) { toast('备份完成：' + r.backupPath); })
      .catch(function (e) { toast('备份失败：' + e.message); });
  }
  function schemeRestore(s) {
    eb('pickFolder', { title: '选择要还原的备份文件夹' }, 600000).then(function (p) {
      if (!p || !p.path) return;
      return callGuarded('schemeRestore', { id: s.id, path: p.path }, '还原会覆盖方案文件夹。').then(function (r) {
        if (r) toast('还原完成：' + r.name);
      });
    }).catch(function (e) { toast('还原失败：' + e.message); });
  }
  function schemeRemove(s) {
    confirmDialog('确认移除', '确定要从列表移除 [' + s.name + '] 吗？\n\n只会从列表移除，不会删除磁盘上的方案文件夹。', '移除').then(function (ok) {
      if (!ok) return;
      eb('schemeRemove', { id: s.id }).then(function () { toast('已移除'); return loadSchemes(); })
        .catch(function (e) { toast('移除失败：' + e.message); });
    });
  }
  function schemeAdd() {
    eb('pickFolder', { title: '选择配置方案文件夹' }, 600000).then(function (p) {
      if (!p || !p.path) return;
      return eb('schemeAdd', { path: p.path }).then(function (r) { toast('已添加：' + r.name); return loadSchemes(); });
    }).catch(function (e) { toast('添加失败：' + e.message); });
  }
  function schemeCreate() {
    inputDialog('新建配置方案', '将在服务器配置根目录下创建新的方案文件夹，名称：', '方案名称').then(function (name) {
      if (!name) return;
      eb('schemeCreate', { name: name }).then(function (r) { toast('已创建：' + r.name); return loadSchemes(); })
        .catch(function (e) { toast('创建失败：' + e.message); });
    });
  }

  // ----- 其他工具 -----
  function switchTool(tool) {
    currentTool = tool;
    Array.prototype.forEach.call(document.querySelectorAll('#toolsNav .tool-item'), function (b) { b.classList.toggle('active', b.dataset.tool === tool); });
    var box = $('toolContent'); box.innerHTML = '';
    if (tool === 'chat') { renderChatLogTool(box); return; }
    if (tool === 'distance') { renderDistanceTool(box); return; }
    renderTemplateTool(box, TEMPLATE_MODULES[tool]);
  }
  function renderTemplateTool(box, module) {
    box.appendChild(el('div', 'dg-muted', '加载中…'));
    eb('templateList', { module: module }).then(function (res) {
      box.innerHTML = '';
      box.appendChild(el('div', 'title', res.title));
      box.appendChild(el('div', 'subtitle dg-muted', res.desc || ''));
      box.appendChild(el('div', 'folder-path dg-muted', '目标文件夹：' + (res.targetFolder || '（未配置）')));
      box.appendChild(el('div', 'folder-path dg-muted', '内置模板目录：' + (res.builtinFolder || '')));
      var row = el('div', 'server-row'); row.style.margin = '10px 0';
      var btnOpen = el('button', 'dg-chip', '打开目标文件夹');
      btnOpen.addEventListener('click', function () { eb('templateOpenTarget', { module: module }).catch(function (e) { toast(e.message); }); });
      row.appendChild(btnOpen);
      var btnCustom = el('button', 'dg-chip', res.isFolder ? '自定义模板包导入…' : '自定义模板导入…');
      btnCustom.addEventListener('click', function () {
        (res.isFolder
          ? eb('pickFolder', { title: '选择' + (res.fileDesc || '模板') + '文件夹' }, 600000)
          : eb('pickFile', { title: '选择' + (res.fileDesc || '模板') + '文件', filter: res.filter ? (res.fileDesc + ' 文件|' + res.filter + '|所有文件|*.*') : '所有文件|*.*' }, 600000)
        ).then(function (p) {
          if (!p || !p.path) return;
          importSource({ source: p.path });
        }).catch(function (e) { toast(e.message); });
      });
      row.appendChild(btnCustom);
      box.appendChild(row);
      box.appendChild(el('div', 'tool-subtitle', '内置模板'));
      if (!(res.builtin || []).length) box.appendChild(el('div', 'dg-muted', '暂无内置模板，可把模板放进内置模板目录后重新打开本页。'));
      (res.builtin || []).forEach(function (item) {
        var r = el('div', 'tool-row');
        r.appendChild(el('span', '', item.summary ? (item.name + ' — ' + item.summary) : item.name));
        var b = el('button', 'row-btn', '导入');
        b.addEventListener('click', function () { importSource({ builtinName: item.name }); });
        r.appendChild(b); box.appendChild(r);
      });
      box.appendChild(el('div', 'tool-subtitle', '该文件夹中已有'));
      var files = res.targetFiles || [];
      box.appendChild(el('div', 'dg-muted', files.length ? files.join('、') : '（暂无文件）'));
      var result = el('div', 'tool-result dg-muted', '');
      box.appendChild(result);
      function importSource(extra) {
        confirmDialog('确认导入', '导入到：\n' + res.targetFolder + '\n\n是否继续？', '导入').then(function (ok) {
          if (!ok) return;
          callGuarded('templateImport', Object.assign({ module: module }, extra), '导入会覆盖目标文件夹中的同名文件。').then(function (r) {
            if (!r) return;
            result.textContent = r.message || '导入完成';
            toast((r.message || '导入完成').split('\n')[0]);
          }).catch(function (e) { result.textContent = '导入失败：' + e.message; toast('导入失败：' + e.message); });
        });
      }
    }).catch(function (e) { box.innerHTML = ''; box.appendChild(el('div', 'dg-muted', '读取失败：' + e.message)); });
  }
  function renderDistanceTool(box) {
    box.appendChild(el('div', 'title', '星系间距查询'));
    box.appendChild(el('div', 'subtitle dg-muted', '按名称、拼音首字母或 ID 搜索星系，计算两点间的光年距离（数据来自 c3q 市场数据，首次查询需要联网，可能需要几秒）。'));
    var row = el('div', 'server-row');
    var sel = document.createElement('select');
    ['曙光服', '晨曦服', '宁静服'].forEach(function (n) { var o = document.createElement('option'); o.value = n; o.textContent = n; sel.appendChild(o); });
    row.appendChild(el('span', 'label', '服务器：')); row.appendChild(sel);
    box.appendChild(row);
    function pickBox(label) {
      var wrap = el('div', 'tool-pick');
      wrap.appendChild(el('div', 'tool-subtitle', label));
      var input = document.createElement('input'); input.className = 'remark-input'; input.placeholder = '输入星系名 / 拼音首字母 / ID'; wrap.appendChild(input);
      var list = el('div', 'suggest-list'); wrap.appendChild(list);
      var chosen = null;
      input.addEventListener('input', function () {
        var q = input.value.trim(); chosen = null; list.innerHTML = '';
        if (!q) return;
        clearTimeout(input._t);
        input._t = setTimeout(function () {
          eb('distanceSearch', { server: sel.value, query: q }, 30000).then(function (res) {
            list.innerHTML = '';
            (res.systems || []).forEach(function (s) {
              var b = el('button', 'suggest-item', s.name + '  ' + s.id + '  ' + Number(s.security || 0).toFixed(1));
              b.addEventListener('click', function () { chosen = s; input.value = s.name; list.innerHTML = ''; });
              list.appendChild(b);
            });
            if (!(res.systems || []).length) list.appendChild(el('div', 'dg-muted', '没有匹配的星系'));
          }).catch(function (e) { toast('查询失败：' + e.message); });
        }, 250);
      });
      return { wrap: wrap, get: function () { return chosen; } };
    }
    var from = pickBox('起点'); var to = pickBox('终点');
    box.appendChild(from.wrap); box.appendChild(to.wrap);
    var go = el('button', 'dg-action', '计算距离');
    var result = el('div', 'tool-result', '');
    go.addEventListener('click', function () {
      var f = from.get(), t = to.get();
      if (!f || !t) { toast('请先从候选列表中分别点选起点和终点星系'); return; }
      eb('distanceCalc', { server: sel.value, fromId: f.id, toId: t.id }, 30000).then(function (r) {
        result.innerHTML = '';
        result.appendChild(el('div', 'dist-line', r.from.name + '  →  ' + r.to.name));
        result.appendChild(el('div', 'dist-result', Number(r.lightYears).toFixed(2) + ' 光年'));
      }).catch(function (e) { toast(e.message); });
    });
    box.appendChild(go); box.appendChild(result);
  }

  // ----- 查看聊天记录 -----
  function cleanupDialog(chars, onConfirm) {
    var mask = el('div', 'modal-mask');
    var dlg = el('div', 'dg-dialog modal');
    dlg.appendChild(el('div', 'modal-title', '清理旧聊天记录'));
    dlg.appendChild(el('div', 'modal-text', '早于保留天数的日志文件会送入回收站（可还原）。请选择要清理的角色：'));
    dlg.appendChild(el('div', 'modal-text', '保留最近（天）：'));
    var daysInput = document.createElement('input');
    daysInput.type = 'number'; daysInput.className = 'modal-input';
    daysInput.min = '1'; daysInput.max = '3650'; daysInput.value = '90';
    daysInput.style.marginBottom = '6px';
    dlg.appendChild(daysInput);
    var list = el('div', 'chat-char-checks');
    var boxes = [];
    chars.forEach(function (c) {
      var lab = el('label', 'chat-char-check');
      var cb = document.createElement('input'); cb.type = 'checkbox'; cb.checked = true; cb.value = c.id;
      lab.appendChild(cb);
      lab.appendChild(el('span', '', c.name + '（' + c.fileCount + ' 个文件）'));
      list.appendChild(lab);
      boxes.push(cb);
    });
    dlg.appendChild(list);
    var row = el('div', 'modal-actions');
    var cancel = el('button', 'dg-chip', '取消');
    var ok = el('button', 'dg-action', '清理');
    cancel.addEventListener('click', function () { mask.remove(); });
    ok.addEventListener('click', function () {
      var days = parseInt(daysInput.value, 10);
      if (!days || days < 1 || days > 3650) { toast('保留天数需在 1~3650 之间'); return; }
      var ids = boxes.filter(function (b) { return b.checked; }).map(function (b) { return b.value; });
      if (!ids.length) { toast('请至少选择一个角色'); return; }
      mask.remove();
      onConfirm(days, ids);
    });
    row.appendChild(cancel); row.appendChild(ok);
    dlg.appendChild(row); mask.appendChild(dlg);
    document.body.appendChild(mask);
  }
  function renderChatLogTool(box) {
    box.appendChild(el('div', 'title', '查看聊天记录'));
    box.appendChild(el('div', 'subtitle dg-muted', '只解析文件名建立索引，先按角色分类、再按频道分类；选好时间段后提取对应的日志文件，按时间顺序合并成一条时间线，生成 txt 并自动用记事本打开。'));
    var dirLine = el('div', 'folder-path dg-muted', '日志目录：');
    box.appendChild(dirLine);
    var row = el('div', 'server-row'); row.style.margin = '8px 0';
    var btnScan = el('button', 'dg-chip', '扫描 / 刷新');
    var btnOpen = el('button', 'dg-chip', '打开目录');
    var btnClean = el('button', 'dg-chip', '清理旧记录');
    row.appendChild(btnScan); row.appendChild(btnOpen); row.appendChild(btnClean);
    box.appendChild(row);

    var pickRow = el('div', 'server-row');
    var charSel = document.createElement('select');
    pickRow.appendChild(el('span', 'label', '角色：')); pickRow.appendChild(charSel);
    var chSel = document.createElement('select');
    pickRow.appendChild(el('span', 'label', '频道：')); pickRow.appendChild(chSel);
    box.appendChild(pickRow);

    var timeRow = el('div', 'server-row'); timeRow.style.margin = '8px 0';
    var fromInput = document.createElement('input'); fromInput.type = 'date'; fromInput.className = 'date-input';
    var toInput = document.createElement('input'); toInput.type = 'date'; toInput.className = 'date-input';
    var btnExtract = el('button', 'dg-action', '提取记录');
    btnExtract.disabled = true;
    timeRow.appendChild(el('span', 'label', '时间段：'));
    timeRow.appendChild(fromInput); timeRow.appendChild(el('span', '', '~')); timeRow.appendChild(toInput);
    timeRow.appendChild(btnExtract);
    box.appendChild(timeRow);

    var status = el('div', 'subtitle dg-muted', '正在准备…'); box.appendChild(status);
    box.appendChild(el('div', 'tool-subtitle', '匹配到的日志文件：'));
    var fileList = el('div', 'chat-file-list'); box.appendChild(fileList);
    var result = el('div', 'tool-result dg-muted', ''); box.appendChild(result);

    var chars = [], charId = '', channel = '', files = [];
    function currentChar() { for (var i = 0; i < chars.length; i++) if (chars[i].id === charId) return chars[i]; return null; }
    function currentChannel() {
      var c = currentChar(); if (!c) return null;
      for (var i = 0; i < c.channels.length; i++) if (c.channels[i].name === channel) return c.channels[i];
      return null;
    }
    function updateMatches() {
      files = currentChannel() ? currentChannel().files : [];
      var from = fromInput.value, to = toInput.value;
      fileList.innerHTML = '';
      if (from && to && to < from) { status.textContent = '结束日期早于开始日期，请重新选择时间段。'; btnExtract.disabled = true; return; }
      var matched = files.filter(function (f) {
        var day = (f.time || '').slice(0, 10);
        return (!from || day >= from) && (!to || day <= to);
      });
      matched.forEach(function (f) {
        var line = el('div', 'chat-file-line', f.time + '  ·  ' + f.sizeKb + ' KB  ·  ' + f.name);
        line.title = f.name; fileList.appendChild(line);
      });
      if (!matched.length) { status.textContent = '该时间段内没有匹配的日志文件，换个时间段试试。'; btnExtract.disabled = true; return; }
      var totalMb = matched.reduce(function (a, b) { return a + (b.sizeKb || 0); }, 0) / 1024;
      var min = matched.reduce(function (a, b) { return a.time < b.time ? a : b; }).time;
      var max = matched.reduce(function (a, b) { return a.time > b.time ? a : b; }).time;
      status.textContent = '匹配 ' + matched.length + ' 个文件，合计 ' + totalMb.toFixed(2) + ' MB（会话时间 ' + min + ' ~ ' + max + '）';
      btnExtract.disabled = false;
    }
    function channelChanged(resetDates) {
      chSel.innerHTML = '';
      var c = currentChar();
      if (c) {
        c.channels.forEach(function (x) {
          var o = document.createElement('option'); o.value = x.name; o.textContent = x.name + '（' + x.count + ' 个文件）'; chSel.appendChild(o);
        });
        if (!channel || !c.channels.some(function (x) { return x.name === channel; })) channel = c.channels.length ? c.channels[0].name : '';
        if (channel) chSel.value = channel;
      }
      if (resetDates) {
        var cur = currentChannel();
        if (cur && cur.files.length) {
          var ts = cur.files.map(function (f) { return f.time; });
          fromInput.value = ts.reduce(function (a, b) { return a < b ? a : b; }).slice(0, 10);
          toInput.value = ts.reduce(function (a, b) { return a > b ? a : b; }).slice(0, 10);
        } else { fromInput.value = ''; toInput.value = ''; }
      }
      updateMatches();
    }
    function fillChars() {
      charSel.innerHTML = '';
      chars.forEach(function (c) {
        var o = document.createElement('option'); o.value = c.id; o.textContent = c.name + '（' + c.id + '，' + c.fileCount + ' 个文件）'; charSel.appendChild(o);
      });
      if (!charId || !chars.some(function (c) { return c.id === charId; })) charId = chars.length ? chars[0].id : '';
      if (charId) charSel.value = charId;
      channel = '';
      channelChanged(true);
    }
    function scan() {
      status.textContent = '正在扫描日志目录（只解析文件名）…';
      btnScan.disabled = true;
      eb('chatLogScan', {}, 60000).then(function (res) {
        btnScan.disabled = false;
        dirLine.textContent = '日志目录：' + res.dir;
        if (!res.exists) { status.textContent = '没有找到日志目录，请确认游戏里开启了聊天记录保存。'; btnExtract.disabled = true; chars = []; charSel.innerHTML = ''; chSel.innerHTML = ''; fileList.innerHTML = ''; btnClean.disabled = true; return; }
        btnClean.disabled = false;
        chars = res.characters || [];
        if (!chars.length) { status.textContent = '目录里没有识别到聊天记录文件。'; btnExtract.disabled = true; charSel.innerHTML = ''; chSel.innerHTML = ''; fileList.innerHTML = ''; return; }
        fillChars();
      }).catch(function (e) { btnScan.disabled = false; status.textContent = '扫描失败：' + e.message; });
    }
    charSel.addEventListener('change', function () { charId = charSel.value; channel = ''; channelChanged(true); });
    chSel.addEventListener('change', function () { channel = chSel.value; channelChanged(true); });
    fromInput.addEventListener('change', updateMatches);
    toInput.addEventListener('change', updateMatches);
    btnScan.addEventListener('click', scan);
    btnOpen.addEventListener('click', function () { eb('chatLogOpenDir').catch(function (e) { toast(e.message); }); });
    btnExtract.addEventListener('click', function () {
      var ch = currentChar();
      if (!ch || !channel || btnExtract.disabled) return;
      btnExtract.disabled = true;
      toast('正在提取…');
      eb('chatLogExtract', { charId: ch.id, channel: channel, from: fromInput.value, to: toInput.value }, 120000).then(function (r) {
        btnExtract.disabled = false;
        result.textContent = r.message || '提取完成';
        toast('提取完成');
      }).catch(function (e) { btnExtract.disabled = false; result.textContent = '生成失败：' + e.message; toast('生成失败：' + e.message); });
    });
    btnClean.addEventListener('click', function () {
      if (!chars.length) { toast('请先扫描日志'); return; }
      cleanupDialog(chars, function (days, ids) {
        toast('正在清理…');
        eb('chatLogCleanup', { days: days, charIds: ids }, 300000).then(function (r) {
          toast(r.message || '清理完成');
          result.textContent = (r.message || '清理完成') + (r.failedItems && r.failedItems.length ? '\n失败明细：\n' + r.failedItems.join('\n') : '');
          scan();
        }).catch(function (e) { toast('清理失败：' + e.message); });
      });
    });
    scan();
  }

  // ----- 使用说明 / 日志 / 更新 -----
  function appendHelpLine(host, text) {
    var div = el('div', 'help-line');
    if (text === '') { div.textContent = ' '; host.appendChild(div); return; }
    var re = /https?:\/\/[^\s]+/g;
    var last = 0, m;
    while ((m = re.exec(text))) {
      if (m.index > last) div.appendChild(document.createTextNode(text.slice(last, m.index)));
      var a = el('a', 'help-link', m[0]);
      a.href = m[0];
      a.dataset.url = m[0];
      a.target = '_blank';
      a.rel = 'noopener';
      a.title = '在浏览器中打开';
      div.appendChild(a);
      last = m.index + m[0].length;
    }
    if (last < text.length) div.appendChild(document.createTextNode(text.slice(last)));
    host.appendChild(div);
  }
  function renderHelp(text) {
    var host = $('helpContent');
    host.innerHTML = '';
    var lines = (text || '').replace(/\r\n/g, '\n').split('\n');
    var i = 0;
    while (i < lines.length) {
      var line = lines[i];
      if (line.trim() === 'EVE BOX 使用说明') {
        host.appendChild(el('div', 'help-line help-main-title', line.trim()));
        i++;
        continue;
      }
      if (line.trim() === '[开源|免费|安全|透明]') {
        host.appendChild(el('div', 'help-line help-subtitle', line.trim()));
        i++;
        continue;
      }
      if (line.trim() === '醉晚月出品') {
        host.appendChild(el('div', 'help-line help-author', line.trim()));
        i++;
        continue;
      }
      if (line.trim() === '【使用步骤】') {
        host.appendChild(el('div', 'help-line', line));
        i++;
        var left = [], right = [];
        while (i < lines.length && lines[i].trim() !== '' && lines[i].trim().charAt(0) !== '【') {
          var rawLine = lines[i];
          var row = rawLine.replace(/^\s+/, '');
          var parts = row.match(/^(\S.*?)\s{3,}(\S.*)$/);
          if (parts) {
            if (parts[1].trim()) left.push(parts[1].trim());
            if (parts[2].trim()) right.push(parts[2].trim());
          } else if (/^\s{10,}\S/.test(rawLine)) {
            right.push(row.trim());
          } else {
            left.push(row.trim());
          }
          i++;
        }
        var grid = el('div', 'help-steps');
        [left, right].forEach(function (col) {
          var box = el('div', 'help-step-col');
          col.forEach(function (txt, idx) {
            box.appendChild(el('div', idx === 0 ? 'help-step-head' : 'help-step-item', txt));
          });
          grid.appendChild(box);
        });
        host.appendChild(grid);
        continue;
      }
      appendHelpLine(host, line);
      i++;
    }
  }
  function loadHelp() {
    if (helpLoaded) return;
    eb('help').then(function (res) { renderHelp(res.content || ''); helpLoaded = true; })
      .catch(function (e) { $('helpContent').textContent = '加载失败：' + e.message; });
  }
  function loadLogs() {
    eb('logs').then(function (res) {
      var box = $('logList'); box.innerHTML = '';
      var list = res.logs || [];
      if (!list.length) { box.appendChild(el('div', 'dg-muted', '暂无日志')); return; }
      list.forEach(function (l) { box.appendChild(el('div', 'log-line', l)); });
    }).catch(function (e) { toast('读取日志失败：' + e.message); });
  }
  function loadUpdate() {
    if (updateInfo) { renderUpdate(); return; }
    eb('appInfo').then(function (res) { updateInfo = res; renderUpdate(); }).catch(function (e) { toast(e.message); });
  }
  function renderUpdate() {
    var box = $('updateContent'); box.innerHTML = '';
    box.appendChild(el('div', 'title', 'EVE BOX ' + (updateInfo.version || '')));
    box.appendChild(el('div', 'subtitle dg-muted', '更新日期：' + (updateInfo.date || '')));
    box.appendChild(el('div', 'tool-subtitle', '更新内容'));
    box.appendChild(el('pre', 'update-pre', updateInfo.notes || ''));
    box.appendChild(el('div', 'subtitle dg-muted', '检查更新会读取线上版本信息；下载与覆盖安装请在浏览器中打开发布页。'));
  }
  function checkUpdate() {
    toast('正在检查更新…');
    eb('checkUpdate', {}, 30000).then(function (res) {
      if (!res.isNewer) { toast('当前已是最新版本（' + (res.current || '') + '）'); return; }
      confirmDialog('发现新版本 ' + (res.latest || ''), (res.notes || '') + '\n\n当前版本：' + (res.current || ''), '打开发布页').then(function (ok) {
        if (ok) openUrl(res.downloadUrl || (updateInfo && updateInfo.releases) || 'https://github.com/johngi666/EVEBox/releases/latest');
      });
    }).catch(function (e) { toast(e.message); });
  }

  // ----- 舰船标签 -----
  function loadShipTag() {
    eb('shipTagState').then(function (r) {
      shipTagEnabled = !!r.enabled;
      $('btnShipTag').textContent = '舰船标签：' + (shipTagEnabled ? '开启' : '关闭');
    }).catch(function () { $('btnShipTag').textContent = '舰船标签：未知'; });
  }
  function toggleShipTag() {
    callGuarded('shipTagToggle', {}, '切换舰船标签会修改 prefs.ini。').then(function (r) {
      if (!r) return;
      shipTagEnabled = !!r.enabled;
      $('btnShipTag').textContent = '舰船标签：' + (shipTagEnabled ? '开启' : '关闭');
      toast('舰船标签已' + (shipTagEnabled ? '开启' : '关闭'));
    }).catch(function (e) { toast('切换失败：' + e.message); });
  }

  function initExtra() {
    Array.prototype.forEach.call(document.querySelectorAll('#toolsNav .tool-item'), function (btn) {
      btn.addEventListener('click', function () { switchTool(btn.dataset.tool); });
    });
    $('btnShipTag').addEventListener('click', toggleShipTag);
    $('btnSchemeAdd').addEventListener('click', schemeAdd);
    $('btnSchemeCreate').addEventListener('click', schemeCreate);
    $('btnLogsRefresh').addEventListener('click', loadLogs);
    $('btnLogsClear').addEventListener('click', function () {
      confirmDialog('清空日志', '确定要清空当前操作日志吗？', '清空').then(function (ok) {
        if (!ok) return;
        eb('clearLogs').then(function () { loadLogs(); toast('日志已清空'); }).catch(function (e) { toast(e.message); });
      });
    });
    $('btnCheckUpdate').addEventListener('click', checkUpdate);
    $('btnGithub').addEventListener('click', function () { openUrl('https://github.com/johngi666/EVEBox'); });
    $('btnGitee').addEventListener('click', function () { openUrl('https://gitee.com/minisangel/EVEBox'); });
    $('helpContent').addEventListener('click', function (e) {
      var a = e.target && e.target.closest ? e.target.closest('a.help-link') : null;
      if (!a) return;
      e.preventDefault();
      eb('openUrl', { url: a.dataset.url }).catch(function (err) { toast('打开失败：' + err.message); });
    });
    loadShipTag();
  }

  // ==================== 配置同步写入 ====================
  function refreshSync() {
    return eb('state').then(function (s) {
      state = Object.assign(state, s || {});
      $('folderPath').textContent = state.configFound
        ? ('配置目录：' + (state.folder || '（未配置）'))
        : '未找到 evesync_config.json（请把程序放到 EVE BOX 目录，或设置环境变量 EVEBOX_CONFIG_DIR）';
      var sel = $('serverSelect');
      if (state.server) sel.value = state.server;
      return eb('scan');
    }).then(function (sc) {
      scan = sc || { users: [], chars: [] };
      renderTables();
    }).catch(function (e) { toast('刷新失败：' + e.message); });
  }
  function switchServerTo(server) {
    var sel = $('serverSelect');
    toast('正在切换服务器…');
    eb('switchServer', { server: server }, 60000).then(function (r) {
      if (r.found) {
        state.server = server;
        state.folder = r.folder;
        toast('已切换到 ' + server);
        refreshSync();
        return;
      }
      confirmDialog('未找到配置文件夹', '没有自动找到「' + server + '」的配置文件夹。\n\n是否手动选择 settings_Default 文件夹？', '手动选择').then(function (ok) {
        if (!ok) { sel.value = state.server || ''; return; }
        eb('pickFolder', { title: '选择 ' + server + ' 的 settings_Default 文件夹' }, 600000).then(function (p) {
          if (!p || !p.path) { sel.value = state.server || ''; return; }
          return eb('switchServer', { server: server, path: p.path }, 60000).then(function (r2) {
            if (r2.found) {
              state.server = server;
              state.folder = r2.folder;
              toast('已切换到 ' + server);
              refreshSync();
            } else sel.value = state.server || '';
          });
        }).catch(function (e) { toast('切换失败：' + e.message); sel.value = state.server || ''; });
      });
    }).catch(function (e) { toast('切换失败：' + e.message); sel.value = state.server || ''; });
  }
  function editUserRemark(td, u) {
    td.innerHTML = '';
    var input = document.createElement('input');
    input.className = 'remark-input';
    input.value = u.remark || '';
    input.maxLength = 80;
    input.placeholder = '用户备注（留空删除）';
    td.appendChild(input);
    input.focus(); input.select();
    var done = false;
    function finish(save) {
      if (done) return; done = true;
      var val = save ? input.value.trim() : (u.remark || '');
      if (save && val !== (u.remark || '')) {
        eb('saveUserRemark', { id: u.id, remark: val }).then(function (res) {
          u.remark = res.remark || val;
          renderTables();
          toast('备注已保存');
        }).catch(function (e) { toast('保存备注失败：' + e.message); renderTables(); });
      } else renderTables();
    }
    input.addEventListener('keydown', function (e) {
      if (e.key === 'Enter') { e.preventDefault(); finish(true); }
      else if (e.key === 'Escape') { finish(false); }
    });
    input.addEventListener('blur', function () { finish(true); });
  }
  function openSyncDialog(kind, item) {
    var isUser = kind === 'user';
    var list = isUser ? scan.users : scan.chars;
    var targets = list.filter(function (x) { return x.fileName !== item.fileName; });
    if (!targets.length) { toast(isUser ? '没有其他用户文件可以同步' : '没有其他角色文件可以同步'); return; }
    var sourceLabel = isUser
      ? (state.privacy
          ? (item.remark ? (maskText(item.remark) + ' (' + maskId(item.id) + ')') : maskId(item.id))
          : (item.remark ? (item.remark + ' (' + item.id + ')') : item.id))
      : maskText(item.name);
    var mask = el('div', 'modal-mask');
    var dlg = el('div', 'dg-dialog modal sync-dialog');
    dlg.appendChild(el('div', 'modal-title', isUser ? '同步用户文件' : '同步角色文件'));
    dlg.appendChild(el('div', 'modal-text', '源文件：' + sourceLabel + '\n选择要覆盖的目标（可多选）：'));
    var checkRow = el('div', 'server-row');
    var btnAll = el('button', 'dg-chip', '全选');
    var btnNone = el('button', 'dg-chip', '全不选');
    checkRow.appendChild(btnAll); checkRow.appendChild(btnNone);
    dlg.appendChild(checkRow);
    var listBox = el('div', 'chat-char-checks');
    dlg.appendChild(listBox);
    var boxes = [];
    targets.forEach(function (t) {
      var lab = el('label', 'chat-char-check');
      var cb = document.createElement('input');
      cb.type = 'checkbox'; cb.value = t.fileName; cb.checked = false;
      lab.appendChild(cb);
      var label = isUser
        ? (t.remark
            ? ((state.privacy ? maskText(t.remark) : t.remark) + ' (' + maskId(t.id) + ')')
            : ('用户 ' + maskId(t.id)))
        : maskText(t.name);
      lab.appendChild(el('span', '', label));
      listBox.appendChild(lab);
      boxes.push(cb);
    });
    btnAll.addEventListener('click', function () { boxes.forEach(function (b) { b.checked = true; }); });
    btnNone.addEventListener('click', function () { boxes.forEach(function (b) { b.checked = false; }); });
    var row = el('div', 'modal-actions');
    var cancel = el('button', 'dg-chip', '取消');
    var ok = el('button', 'dg-action', '同步');
    cancel.addEventListener('click', function () { mask.remove(); });
    ok.addEventListener('click', function () {
      var chosen = boxes.filter(function (b) { return b.checked; }).map(function (b) { return b.value; });
      if (!chosen.length) { toast('请至少选择一个目标文件'); return; }
      mask.remove();
      toast('正在同步…');
      callGuarded('syncSingle', { fileName: item.fileName, targetFiles: chosen }, '同步会覆盖选中的配置文件。').then(function (r) {
        if (!r) return;
        toast(r.message || ('同步完成，共同步 ' + (r.count || 0) + ' 个文件'));
        refreshSync();
      }).catch(function (e) { toast('同步失败：' + e.message); });
    });
    row.appendChild(cancel); row.appendChild(ok);
    dlg.appendChild(row); mask.appendChild(dlg);
    document.body.appendChild(mask);
  }

  init();
})();
