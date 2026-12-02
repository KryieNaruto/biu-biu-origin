/* 预设编辑器前端：原生 JS，无框架。读取 /api/model 渲染五页签，改单元格后 POST /api/save。 */
(function () {
  'use strict';

  // ── 状态 ───────────────────────────────────────────────
  var state = {
    categories: [],
    activeCategoryId: null,
    activeSource: null, // 当前来源：xlsx 有 columns/rows，场景有 json
    search: '',
    dirty: new Map(),   // key -> {file, sheet, row, column, value}
    saving: false
  };

  var els = {};

  function $(id) {
    return document.getElementById(id);
  }

  // ── 初始化 ─────────────────────────────────────────────
  function boot() {
    els.tabs = $('tabs');
    els.dirtyCount = $('dirty-count');
    els.saveBtn = $('save-btn');
    els.sourceList = $('source-list');
    els.sourceTitle = $('source-title');
    els.search = $('search');
    els.rowCount = $('row-count');
    els.tableWrap = $('table-wrap');
    els.scenePanel = $('scene-panel');
    els.sceneJson = $('scene-json');
    els.status = $('status');

    bindEvents();
    updateDirtyUi();

    loadModel().then(function () {
      var first = state.categories[0];
      if (!first) {
        setStatus('err', '模型里没有任何页签');
        return;
      }
      renderTabs();
      selectCategory(first.id);
      setStatus('ok', '已连接服务');
    }).catch(function () {
      // loadModel 已在状态区提示
    });
  }

  // ── 数据加载 ───────────────────────────────────────────
  function loadModel() {
    return fetch('/api/model', { cache: 'no-store' })
      .then(function (resp) { return resp.json(); })
      .then(function (data) {
        if (!data || !data.ok) {
          throw new Error((data && data.error) || '未知错误');
        }
        state.categories = data.categories || [];
        return data;
      })
      .catch(function (err) {
        setStatus('err', '读取模型失败：' + err.message);
        throw err;
      });
  }

  // ── 页签 ───────────────────────────────────────────────
  function renderTabs() {
    els.tabs.textContent = '';
    state.categories.forEach(function (cat) {
      var btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'tab';
      btn.textContent = cat.title;
      btn.dataset.categoryId = cat.id;
      btn.addEventListener('click', function () { selectCategory(cat.id); });
      els.tabs.appendChild(btn);
    });
    updateTabActive();
  }

  function updateTabActive() {
    var buttons = els.tabs.querySelectorAll('.tab');
    for (var i = 0; i < buttons.length; i++) {
      var active = buttons[i].dataset.categoryId === state.activeCategoryId;
      buttons[i].classList.toggle('active', active);
    }
  }

  function findCategory(id) {
    for (var i = 0; i < state.categories.length; i++) {
      if (state.categories[i].id === id) return state.categories[i];
    }
    return null;
  }

  function selectCategory(id) {
    state.activeCategoryId = id;
    state.search = '';
    els.search.value = '';
    updateTabActive();

    var cat = findCategory(id);
    if (!cat || !cat.sources.length) {
      state.activeSource = null;
      renderSources(cat);
      clearEditor();
      return;
    }
    state.activeSource = cat.sources[0];
    renderSources(cat);
    showSource();
  }

  // ── 来源列表 ───────────────────────────────────────────
  function renderSources(cat) {
    els.sourceList.textContent = '';
    if (!cat) return;
    cat.sources.forEach(function (source) {
      var li = document.createElement('li');
      var btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'source-item' +
        (sameSource(state.activeSource, source) ? ' active' : '');
      btn.textContent = sourceLabel(source);
      btn.addEventListener('click', function () { selectSource(source); });
      li.appendChild(btn);
      els.sourceList.appendChild(li);
    });
  }

  function updateSourceActive() {
    var buttons = els.sourceList.querySelectorAll('.source-item');
    var cat = findCategory(state.activeCategoryId);
    if (!cat) return;
    var i = 0;
    cat.sources.forEach(function (source, index) {
      if (i < buttons.length) {
        buttons[i].classList.toggle('active', sameSource(state.activeSource, source));
        i++;
      }
    });
  }

  function sameSource(a, b) {
    return !!a && !!b && a.file === b.file && a.sheet === b.sheet;
  }

  function sourceLabel(source) {
    var name = source.sheet || '';
    if (source.rows) return name + ' (' + source.rows.length + ')';
    return name + '（只读）';
  }

  function selectSource(source) {
    state.activeSource = source;
    state.search = '';
    els.search.value = '';
    updateSourceActive();
    showSource();
  }

  // ── 编辑区 ─────────────────────────────────────────────
  function sourceTitle(source) {
    return (source.file || '') + ' / ' + (source.sheet || '');
  }

  function showSource() {
    var source = state.activeSource;
    if (!source) {
      clearEditor();
      return;
    }
    els.sourceTitle.textContent = sourceTitle(source);
    if (source.json !== undefined) {
      renderScene(source);
      return;
    }
    els.scenePanel.hidden = true;
    els.tableWrap.hidden = false;
    els.search.disabled = false;
    renderTable();
  }

  function renderScene(source) {
    els.tableWrap.hidden = true;
    els.tableWrap.textContent = '';
    els.scenePanel.hidden = false;
    els.search.disabled = true;
    els.rowCount.textContent = '只读';
    var json = source.json;
    var text;
    if (json && json.error) {
      text = '读取失败：' + json.error;
    } else {
      text = JSON.stringify(json, null, 2);
    }
    els.sceneJson.textContent = text;
  }

  function clearEditor() {
    els.tableWrap.textContent = '';
    els.scenePanel.hidden = true;
    els.sceneJson.textContent = '';
    els.sourceTitle.textContent = '';
    els.rowCount.textContent = '';
  }

  // ── 表格 ───────────────────────────────────────────────
  function renderTable() {
    var source = state.activeSource;
    els.tableWrap.textContent = '';
    if (!source || !source.rows) return;

    var columns = source.columns || [];
    var rows = filteredRows(source);
    els.rowCount.textContent = rows.length + ' / ' + source.rows.length + ' 行';

    var table = document.createElement('table');
    table.className = 'grid';

    var thead = document.createElement('thead');
    var headRow = document.createElement('tr');
    var corner = document.createElement('th');
    corner.className = 'row-num';
    corner.textContent = '#';
    headRow.appendChild(corner);
    columns.forEach(function (col) { headRow.appendChild(buildHeaderCell(col)); });
    thead.appendChild(headRow);
    table.appendChild(thead);

    var tbody = document.createElement('tbody');
    rows.forEach(function (rowObj) {
      var tr = document.createElement('tr');
      var numCell = document.createElement('th');
      numCell.className = 'row-num';
      numCell.textContent = String(rowObj.row);
      tr.appendChild(numCell);
      columns.forEach(function (col) {
        tr.appendChild(buildDataCell(source, rowObj, col));
      });
      tbody.appendChild(tr);
    });
    table.appendChild(tbody);
    els.tableWrap.appendChild(table);
  }

  function buildHeaderCell(col) {
    var th = document.createElement('th');
    if (col.note) th.title = col.note;
    var name = document.createElement('div');
    name.className = 'col-name';
    name.textContent = col.label || col.name || '';
    th.appendChild(name);
    var type = document.createElement('div');
    type.className = 'col-type';
    type.textContent = col.type || '';
    th.appendChild(type);
    return th;
  }

  function buildDataCell(source, rowObj, col) {
    var td = document.createElement('td');
    td.className = 'cell';
    var key = cellKey(source, rowObj.row, col.name);
    td.textContent = valueToText(effectiveValue(rowObj, col));
    if (state.dirty.has(key)) td.classList.add('dirty');
    td.addEventListener('click', function () {
      beginEdit(td, source, rowObj, col);
    });
    return td;
  }

  function filteredRows(source) {
    var q = state.search.trim().toLowerCase();
    if (!q) return source.rows;
    var columns = source.columns || [];
    return source.rows.filter(function (rowObj) {
      for (var i = 0; i < columns.length; i++) {
        var cell = valueToText(rowObj.values[columns[i].index - 1]).toLowerCase();
        if (cell.indexOf(q) !== -1) return true;
      }
      return false;
    });
  }

  function onSearch() {
    state.search = els.search.value;
    if (state.activeSource && state.activeSource.rows) {
      renderTable();
    }
  }

  // ── 单元格编辑 ─────────────────────────────────────────
  function beginEdit(td, source, rowObj, col) {
    if (td.dataset.editing === '1') return;

    var key = cellKey(source, rowObj.row, col.name);
    var original = rowObj.values[col.index - 1];
    var currentText = valueToText(effectiveValue(rowObj, col));

    td.dataset.editing = '1';
    td.textContent = '';

    var input = document.createElement('input');
    input.className = 'cell-input';
    input.type = isNumeric(col.type) ? 'number' : 'text';
    if (isNumeric(col.type)) input.step = 'any';
    input.value = currentText;
    td.appendChild(input);
    input.focus();
    if (input.select) input.select();

    var cancelled = false;

    function finish(commit) {
      if (td.dataset.editing !== '1') return;
      td.dataset.editing = '';

      if (!commit) {
        td.textContent = currentText;
        return;
      }
      commitEdit(source, rowObj, col, original, input.value);
      td.textContent = valueToText(effectiveValue(rowObj, col));
      td.classList.toggle('dirty', state.dirty.has(key));
      updateDirtyUi();
    }

    input.addEventListener('keydown', function (ev) {
      if (ev.key === 'Enter') {
        ev.preventDefault();
        finish(true);
      } else if (ev.key === 'Escape') {
        ev.preventDefault();
        cancelled = true;
        finish(false);
      }
    });
    input.addEventListener('blur', function () {
      if (cancelled) return;
      finish(true);
    });
  }

  function commitEdit(source, rowObj, col, original, entered) {
    var key = cellKey(source, rowObj.row, col.name);
    if (cellValuesEqual(col.type, original, entered)) {
      state.dirty.delete(key);
      return;
    }
    var value = entered;
    if (value === '' && isNumeric(col.type)) {
      value = null; // 清空数字单元格 → 让后端置空
    }
    state.dirty.set(key, {
      file: source.file,
      sheet: source.sheet,
      row: rowObj.row,
      column: col.name,
      value: value
    });
  }

  function cellValuesEqual(type, original, entered) {
    var a = valueToText(original);
    var b = valueToText(entered);
    if (a === b) return true;
    if (isNumeric(type)) {
      var na = parseNum(a);
      var nb = parseNum(b);
      if (na !== null && nb !== null) return na === nb;
    }
    return false;
  }

  function isNumeric(type) {
    var t = String(type || '').toLowerCase();
    return t.indexOf('int') === 0 || t.indexOf('float') === 0;
  }

  function parseNum(text) {
    if (text === '') return null;
    var n = Number(text);
    return isFinite(n) ? n : null;
  }

  function effectiveValue(rowObj, col) {
    var key = cellKey(state.activeSource, rowObj.row, col.name);
    var edit = state.dirty.get(key);
    if (edit) return edit.value;
    return rowObj.values[col.index - 1];
  }

  function cellKey(source, row, column) {
    return (source.file || '') + '|' + (source.sheet || '') + '|' + row + '|' + column;
  }

  function valueToText(value) {
    if (value === null || value === undefined) return '';
    return String(value);
  }

  // ── 保存 ───────────────────────────────────────────────
  function updateDirtyUi() {
    var n = state.dirty.size;
    els.dirtyCount.textContent = '未保存 ' + n + ' 处';
    els.saveBtn.disabled = n === 0 || state.saving;
  }

  function save() {
    if (state.saving || state.dirty.size === 0) return;

    var edits = [];
    state.dirty.forEach(function (edit) {
      edits.push({
        file: edit.file,
        sheet: edit.sheet,
        row: edit.row,
        column: edit.column,
        value: edit.value
      });
    });

    state.saving = true;
    els.saveBtn.disabled = true;
    els.saveBtn.textContent = '保存中…';
    setStatus('idle', '保存中…');

    fetch('/api/save', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ edits: edits, generate: true })
    })
      .then(function (resp) { return resp.json(); })
      .then(handleSaveResult)
      .catch(function (err) {
        finishSaving();
        setStatus('err', '保存请求失败：' + err.message);
      });
  }

  function handleSaveResult(result) {
    if (result && result.ok) {
      setStatus('ok', '保存成功：' + (result.output || ''));
      state.dirty.clear();
      var snapshot = {
        categoryId: state.activeCategoryId,
        source: state.activeSource
          ? { file: state.activeSource.file, sheet: state.activeSource.sheet }
          : null,
        search: state.search
      };
      return loadModel().then(function () {
        restoreAfterRefresh(snapshot);
        finishSaving();
      }).catch(function () {
        finishSaving();
      });
    }

    setStatus('err', saveErrorMessage(result), result && result.output ? result.output : '');
    finishSaving();
  }

  function saveErrorMessage(result) {
    if (!result) return '保存失败：服务无响应';
    if (result.error) return '保存失败：' + result.error;
    if (result.stage === 'validate') return '保存失败：校验未通过（磁盘已还原）';
    if (result.stage === 'generate') return '保存失败：生成失败（磁盘已还原）';
    return '保存失败';
  }

  function finishSaving() {
    state.saving = false;
    els.saveBtn.textContent = '保存';
    updateDirtyUi();
  }

  function restoreAfterRefresh(snapshot) {
    var cat = findCategory(snapshot.categoryId) || state.categories[0];
    if (!cat) {
      state.activeSource = null;
      clearEditor();
      return;
    }

    state.activeCategoryId = cat.id;
    state.search = snapshot.search || '';
    els.search.value = state.search;

    var source = null;
    if (snapshot.source) {
      source = cat.sources.filter(function (s) {
        return s.file === snapshot.source.file && s.sheet === snapshot.source.sheet;
      })[0] || null;
    }
    if (!source) source = cat.sources[0] || null;
    state.activeSource = source;

    renderTabs();
    renderSources(cat);
    if (source) {
      showSource();
    } else {
      clearEditor();
    }
  }

  // ── 状态区 ─────────────────────────────────────────────
  function setStatus(kind, text, output) {
    els.status.className = 'status ' + kind;
    els.status.textContent = '';

    var line = document.createElement('div');
    line.textContent = text;
    els.status.appendChild(line);

    if (output) {
      var pre = document.createElement('pre');
      pre.textContent = output;
      els.status.appendChild(pre);
    }
  }

  // ── 事件 ───────────────────────────────────────────────
  function bindEvents() {
    els.saveBtn.addEventListener('click', save);
    els.search.addEventListener('input', onSearch);

    document.addEventListener('keydown', function (ev) {
      if ((ev.ctrlKey || ev.metaKey) && (ev.key === 's' || ev.key === 'S')) {
        ev.preventDefault();
        save();
      }
    });

    window.addEventListener('beforeunload', function (ev) {
      if (state.dirty.size > 0) {
        ev.preventDefault();
        ev.returnValue = '';
      }
    });
  }

  boot();
})();