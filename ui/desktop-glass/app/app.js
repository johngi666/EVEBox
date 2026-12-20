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
  function actionCell(fileName) {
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
    b2.addEventListener('click', function () { toast('PoC 阶段：「同步」对话框待迁移'); });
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
        tr.appendChild(actionCell(u.fileName));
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
        tr.appendChild(actionCell(c.fileName));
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
    if (page !== 'sync' && page !== 'backup') {
      var label = page === 'scheme' ? '配置方案管理' : page === 'tools' ? '其他工具' : page === 'help' ? '使用说明' : page === 'logs' ? '操作日志' : '更新';
      toast('「' + label + '」页面待迁移到新 UI（PoC 阶段）');
      return;
    }
    currentPage = page;
    Array.prototype.forEach.call(document.querySelectorAll('#nav .nav-item[data-page]'), function (b) {
      b.classList.toggle('active', b.dataset.page === page);
    });
    $('page-sync').hidden = page !== 'sync';
    $('page-backup').hidden = page !== 'backup';
    if (page === 'sync') renderTables();
    else loadBackupList();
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
      if (currentPage === 'backup') renderBackupTable();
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
