/* 预设编辑器前端：原生 JS，无框架。渲染页签（人物/怪物/武器/子弹/词条/选项/系统预设 + 高级模式场景），改单元格后 POST /api/save。 */
(function () {
  'use strict';

  // ── 状态 ───────────────────────────────────────────────
  var state = {
    categories: [],
    entities: {},       // /api/model 的 entities：五族实体
    sheets: {},         // /api/model 的 sheets：用于数字列号 → 列名
    advanced: false,    // 高级模式：额外显示原始分类页签
    activeCategoryId: null,
    activeFamilyId: null,
    activeEntityId: null,
    mode: 'entity',     // 'entity' | 'category'
    activeSource: null, // 当前来源：xlsx 有 columns/rows，场景有 json
    search: '',
    dirty: new Map(),   // key -> {file, sheet, row, column(列名), value}
    sceneDirty: new Map(), // path -> value（地牢生成配置）
    tileDirty: new Map(),  // path -> value（地块/物件外观）
    systemDirty: new Map(), // path -> value（系统预设）
    metaByKey: new Map(),  // 单元格 key -> {label, description, details}，悬浮窗查询用
    selectedRow: null,     // {key: <source 唯一键>, row: <行号>}，用于整行高亮
    saving: false,
    publishing: false
  };

  var els = {};

  function $(id) {
    return document.getElementById(id);
  }

  // ── 初始化 ─────────────────────────────────────────────
  function boot() {
    els.tabs = $('tabs');
    els.panelTitle = $('panel-title');
    els.advancedToggle = $('advanced-toggle');
    els.dirtyCount = $('dirty-count');
    els.saveBtn = $('save-btn');
    els.publishBtn = $('publish-btn');
    els.sourceList = $('source-list');
    els.sourceTitle = $('source-title');
    els.search = $('search');
    els.rowCount = $('row-count');
    els.tableWrap = $('table-wrap');
    els.scenePanel = $('scene-panel');
    els.sceneHint = $('scene-hint');
    els.sceneForm = $('scene-form');
    els.sceneJson = $('scene-json');
    els.status = $('status');
    els.hoverCard = $('hover-card');

    bindEvents();
    updateDirtyUi();

    loadModel().then(function () {
      var hash = (window.location.hash || '').replace(/^#/, '');
      if (hash) {
        var parts = hash.split('/');
        if (parts.length === 2 && state.entities[parts[0]]) {
          state.activeEntityId = parts[1];
          selectFamily(parts[0]);
          setStatus('ok', '已连接服务');
          return;
        }
      }
      var family = state.entities.characters ? 'characters' : familyIds()[0];
      if (family) {
        renderTabs();
        selectFamily(family);
      } else if (state.categories.length) {
        // 后端还没提供 entities：退回第一个常规分类页签。
        var primary = state.categories.filter(function (c) { return !c.advanced; })[0] ||
          state.categories[0];
        renderTabs();
        selectCategory(primary.id);
      } else {
        setStatus('err', '模型里没有任何页签');
        return;
      }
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
        state.entities = data.entities || {};
        state.sheets = data.sheets || {};
        return data;
      })
      .catch(function (err) {
        setStatus('err', '读取模型失败：' + err.message);
        throw err;
      });
  }

  // ── 页签 ───────────────────────────────────────────────
  var FAMILY_ORDER = ['characters', 'monsters', 'weapons', 'projectiles', 'skills'];

  function familyIds() {
    var ids = [];
    FAMILY_ORDER.forEach(function (id) {
      if (state.entities && state.entities[id]) ids.push(id);
    });
    Object.keys(state.entities || {}).forEach(function (id) {
      if (FAMILY_ORDER.indexOf(id) === -1) ids.push(id);
    });
    return ids;
  }

  function renderTabs() {
    els.tabs.textContent = '';
    familyIds().forEach(function (fid) {
      var fam = state.entities[fid];
      var btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'tab';
      btn.textContent = fam.title || fid;
      btn.dataset.kind = 'entity';
      btn.dataset.familyId = fid;
      btn.addEventListener('click', function () { selectFamily(fid); });
      els.tabs.appendChild(btn);
    });
    // 常规页签：词条 / 遗物 / 升级 / 装备；原始 sheet 与场景只在高级模式出现。
    state.categories.forEach(function (cat) {
      if (cat.advanced && !state.advanced) return;
      var btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'tab';
      btn.textContent = cat.advanced
        ? (cat.id === 'scene' ? '场景' : '原始 · ' + (cat.title || cat.id))
        : (cat.title || cat.id);
      btn.dataset.kind = 'category';
      btn.dataset.categoryId = cat.id;
      btn.addEventListener('click', function () { selectCategory(cat.id); });
      els.tabs.appendChild(btn);
    });
    updateTabActive();
  }

  function updateTabActive() {
    var buttons = els.tabs.querySelectorAll('.tab');
    for (var i = 0; i < buttons.length; i++) {
      var btn = buttons[i];
      var active;
      if (btn.dataset.kind === 'category') {
        active = state.mode === 'category' && btn.dataset.categoryId === state.activeCategoryId;
      } else {
        active = state.mode === 'entity' && btn.dataset.familyId === state.activeFamilyId;
      }
      btn.classList.toggle('active', active);
    }
  }

  function selectFamily(id) {
    state.mode = 'entity';
    state.activeFamilyId = id;
    state.search = '';
    els.search.value = '';
    var fam = state.entities[id];
    if (!fam) {
      renderTabs();
      clearEditor();
      return;
    }
    var known = false;
    (fam.list || []).forEach(function (entity) {
      if (entity.id === state.activeEntityId) known = true;
    });
    if (!known) {
      state.activeEntityId = (fam.list && fam.list[0])
        ? fam.list[0].id
        : (Object.keys(fam.forms || {})[0] || null);
    }
    renderTabs();
    renderEntityList();
    showEntity();
  }

  function selectEntity(id) {
    state.activeEntityId = id;
    renderEntityList();
    showEntity();
  }

  function renderEntityList() {
    var fam = state.entities[state.activeFamilyId];
    els.sourceList.textContent = '';
    els.panelTitle.textContent = fam ? (fam.title || state.activeFamilyId) : '';
    if (!fam) return;
    (fam.list || []).forEach(function (entity) {
      var li = document.createElement('li');
      var btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'source-item' + (entity.id === state.activeEntityId ? ' active' : '');
      var label = document.createElement('span');
      label.className = 'entity-label';
      label.textContent = entity.label || entity.id;
      var id = document.createElement('span');
      id.className = 'entity-id';
      id.textContent = entity.id;
      btn.appendChild(label);
      btn.appendChild(id);
      btn.addEventListener('click', function () { selectEntity(entity.id); });
      li.appendChild(btn);
      els.sourceList.appendChild(li);
    });
  }

  function onAdvancedToggle() {
    state.advanced = els.advancedToggle.checked;
    var fid = state.activeFamilyId && state.entities[state.activeFamilyId]
      ? state.activeFamilyId
      : (state.entities.characters ? 'characters' : familyIds()[0]);

    if (!state.advanced && state.mode === 'category') {
      var cat = findCategory(state.activeCategoryId);
      // 常规类别（词条/遗物/升级/装备）切回普通模式时留在原地。
      if (cat && !cat.advanced) { renderTabs(); return; }
      if (fid) { selectFamily(fid); return; }
    }
    renderTabs();
  }

  function findCategory(id) {
    for (var i = 0; i < state.categories.length; i++) {
      if (state.categories[i].id === id) return state.categories[i];
    }
    return null;
  }

  function selectCategory(id) {
    state.mode = 'category';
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
    els.panelTitle.textContent = '来源表';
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
    if (source.file === 'json:dungeon_generation') {
      var sceneCount = source.scene ? countFields(source.scene) : 0;
      return '地牢生成（' + sceneCount + ' 项）';
    }
    if (source.file === 'json:tile_catalog') {
      var tileCount = source.scene ? countFields(source.scene) : 0;
      return '地块外观（' + tileCount + ' 项）';
    }
    if (source.file === 'json:system_presets') {
      var systemCount = source.system ? countFields(source.system) : 0;
      return '系统预设（' + systemCount + ' 项）';
    }
    var name = source.sheet || '';
    if (source.missing) return name + '（未生成）';
    if (source.rows) return name + ' (' + source.rows.length + ')';
    return name + '（只读）';
  }

  function countFields(node) {
    var n = (node.fields || []).length;
    (node.items || []).forEach(function (child) { n += countFields(child); });
    (node.models || []).forEach(function (child) { n += countFields(child); });
    return n;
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
    if (source.missing) {
      renderSourceError(source);
      return;
    }
    if (source.file === 'json:dungeon_generation') {
      renderSceneForm(source);
      return;
    }
    if (source.file === 'json:tile_catalog') {
      renderTileForm(source);
      return;
    }
    if (source.file === 'json:system_presets') {
      renderSystemForm(source);
      return;
    }
    if (source.scene !== undefined) {
      // 未知 JSON 来源兜底：按地牢生成表单渲染。
      renderSceneForm(source);
      return;
    }
    els.scenePanel.hidden = true;
    els.tableWrap.hidden = false;
    els.search.disabled = false;
    renderTable();
  }

  // ── 场景：可编辑分组表单（dungeon_generation） ─────────
  function renderSceneForm(source, dirtyMap) {
    beginFormPanel();
    if (source.error || !source.scene) {
      appendFormError(source.error || '无场景数据');
      return;
    }
    var dirty = dirtyMap || state.sceneDirty;
    var scene = source.scene;
    (scene.sections || []).forEach(function (section) {
      var block = document.createElement('section');
      block.className = 'scene-section';
      block.appendChild(sectionTitle(section.title || section.id));
      var grid = document.createElement('div');
      grid.className = 'scene-grid';
      (section.fields || []).forEach(function (field) {
        grid.appendChild(buildField(field, dirty));
      });
      block.appendChild(grid);
      els.sceneForm.appendChild(block);
    });
  }

  // ── 系统预设：可编辑分组表单（system_presets） ─────────
  function renderSystemForm(source) {
    beginFormPanel();
    var system = source.system;
    if (source.error || !system || system.error) {
      appendFormError(source.error || (system && system.error) || '无系统预设数据');
      return;
    }
    (system.sections || []).forEach(function (section) {
      var block = document.createElement('section');
      block.className = 'scene-section';
      block.appendChild(sectionTitle(section.title || section.id));
      var grid = document.createElement('div');
      grid.className = 'scene-grid';
      (section.fields || []).forEach(function (field) {
        grid.appendChild(buildField(field, state.systemDirty));
      });
      block.appendChild(grid);
      els.sceneForm.appendChild(block);
    });
  }

  // ── 场景：地块/物件外观递归表单（tile_catalog） ────────
  function renderTileForm(source) {
    beginFormPanel();
    if (source.error || !source.scene) {
      appendFormError(source.error || '无地块数据');
      return;
    }
    (source.scene.sections || []).forEach(function (section) {
      var block = document.createElement('section');
      block.className = 'scene-section';
      block.appendChild(sectionTitle(section.title || section.id));
      renderTileNodeBody(section, block);
      els.sceneForm.appendChild(block);
    });
  }

  function beginFormPanel() {
    els.tableWrap.hidden = true;
    els.tableWrap.textContent = '';
    els.scenePanel.hidden = false;
    els.search.disabled = true;
    els.rowCount.textContent = '';
    els.sceneJson.hidden = true;
    els.sceneJson.textContent = '';
    els.sceneHint.hidden = true;
    els.sceneForm.hidden = false;
    els.sceneForm.textContent = '';
  }

  function appendFormError(message) {
    var err = document.createElement('p');
    err.className = 'hint err-hint';
    err.textContent = '读取失败：' + message;
    els.sceneForm.appendChild(err);
  }

  function renderSourceError(source) {
    beginFormPanel();
    appendFormError(source.error || '表未生成');
  }

  function sectionTitle(text) {
    var title = document.createElement('h3');
    title.className = 'scene-section-title';
    title.textContent = text;
    return title;
  }

  function renderTileNodeBody(node, parent) {
    if (node.fields && node.fields.length) {
      var grid = document.createElement('div');
      grid.className = 'scene-grid';
      node.fields.forEach(function (field) {
        grid.appendChild(buildField(field, state.tileDirty));
      });
      parent.appendChild(grid);
    }
    (node.items || []).forEach(function (child) {
      parent.appendChild(buildTileCard(child));
    });
    if (node.models && node.models.length) {
      var wrapper = document.createElement('div');
      wrapper.className = 'tile-models';
      var caption = document.createElement('div');
      caption.className = 'tile-models-title';
      caption.textContent = '模型';
      wrapper.appendChild(caption);
      node.models.forEach(function (child) {
        wrapper.appendChild(buildTileCard(child));
      });
      parent.appendChild(wrapper);
    }
  }

  function buildTileCard(node) {
    var card = document.createElement('div');
    card.className = 'tile-card';
    var title = document.createElement('div');
    title.className = 'tile-card-title';
    title.textContent = node.title || node.path || '';
    title.title = node.path || '';
    card.appendChild(title);
    renderTileNodeBody(node, card);
    return card;
  }

  // ── 通用字段控件（场景 / 地块共用） ────────────────────
  function buildField(field, dirtyMap) {
    var wrap = document.createElement('label');
    wrap.className = 'scene-field';
    if (dirtyMap.has(field.path)) wrap.classList.add('dirty');

    var label = document.createElement('span');
    label.className = 'scene-field-label';
    label.textContent = field.label || field.path;
    label.title = field.path;
    wrap.appendChild(label);

    if (field.readonly) {
      var readonly = document.createElement('span');
      readonly.className = 'scene-readonly';
      readonly.textContent = valueToText(field.value);
      readonly.title = valueToText(field.value);
      wrap.appendChild(readonly);
      return wrap;
    }

    var value = fieldValue(field, dirtyMap);
    var control;
    if (field.type === 'bool') {
      control = document.createElement('input');
      control.type = 'checkbox';
      control.className = 'scene-input';
      control.checked = !!value;
      control.addEventListener('change', function () {
        setFieldValue(field, control.checked, wrap, dirtyMap);
      });
    } else {
      control = document.createElement('input');
      control.className = 'scene-input';
      var numeric = field.type === 'int' || field.type === 'float';
      control.type = numeric ? 'number' : 'text';
      if (field.type === 'int') control.step = '1';
      if (field.type === 'float') control.step = 'any';
      if (typeof field.min === 'number') control.min = String(field.min);
      if (typeof field.max === 'number') control.max = String(field.max);
      if (field.type === 'color') {
        control.placeholder = '#RRGGBB 或 #RRGGBBAA';
        control.classList.add('tile-color-input');
      }
      control.value = valueToText(value);
      var onInput = function () { setFieldValue(field, control.value, wrap, dirtyMap); };
      control.addEventListener('input', onInput);
      control.addEventListener('change', onInput);
    }
    wrap.appendChild(control);
    return wrap;
  }

  function fieldValue(field, dirtyMap) {
    if (dirtyMap.has(field.path)) return dirtyMap.get(field.path);
    return field.value;
  }

  function fieldValuesEqual(field, value) {
    if (field.type === 'bool') return !!value === !!field.value;
    if (field.type === 'int' || field.type === 'float') {
      if (value === '' || value === null || value === undefined) return false;
      var a = Number(field.value);
      var b = Number(value);
      return isFinite(a) && isFinite(b) && a === b;
    }
    return valueToText(value) === valueToText(field.value);
  }

  function setFieldValue(field, value, wrap, dirtyMap) {
    if (fieldValuesEqual(field, value)) {
      dirtyMap.delete(field.path);
    } else {
      dirtyMap.set(field.path, value);
    }
    wrap.classList.toggle('dirty', dirtyMap.has(field.path));
    updateDirtyUi();
  }

  function clearEditor() {
    els.tableWrap.textContent = '';
    els.scenePanel.hidden = true;
    els.sceneForm.hidden = true;
    els.sceneForm.textContent = '';
    els.sceneJson.hidden = false;
    els.sceneJson.textContent = '';
    els.sceneHint.hidden = false;
    els.sourceTitle.textContent = '';
    els.rowCount.textContent = '';
  }

  // ── 实体表单（人物/怪物/武器/子弹/技能） ───────────────
  function showEntity() {
    var fam = state.entities[state.activeFamilyId];
    var form = fam && fam.forms ? fam.forms[state.activeEntityId] : null;
    beginFormPanel();
    if (!form) {
      appendFormError('该实体没有可编辑数据');
      return;
    }
    els.sourceTitle.textContent =
      (fam.title || state.activeFamilyId) + ' / ' + (form.label || state.activeEntityId || '');
    (form.sections || []).forEach(function (section) {
      var block = document.createElement('section');
      block.className = 'scene-section';
      block.appendChild(sectionTitle(section.title || ''));
      var fields = section.fields || [];
      if (!fields.length) {
        var empty = document.createElement('div');
        empty.className = 'section-empty';
        empty.textContent = section.affix ? '（暂无词条）' : '（暂无字段）';
        block.appendChild(empty);
      } else {
        var grid = document.createElement('div');
        grid.className = 'scene-grid';
        fields.forEach(function (field) {
          grid.appendChild(buildEntityField(field, state.dirty));
        });
        block.appendChild(grid);
      }
      if (section.affix) {
        block.appendChild(buildAffixFooter(section.affix));
      }
      els.sceneForm.appendChild(block);
    });
  }

  function buildAffixFooter(affix) {
    var footer = document.createElement('div');
    footer.className = 'affix-footer';

    var count = document.createElement('span');
    count.className = 'affix-count';
    count.textContent = affix.count + ' / ' + affix.max + ' 条词条';
    footer.appendChild(count);

    if (affix.hint) {
      var hint = document.createElement('div');
      hint.className = 'section-empty';
      hint.textContent = affix.hint;
      footer.appendChild(hint);
    }

    var btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'scene-combo-btn affix-add-btn';
    btn.textContent = '＋ 添加词条';
    btn.disabled = !affix.canAdd;
    btn.title = affix.hint || '';
    btn.addEventListener('click', function () {
      if (state.dirty.size + state.sceneDirty.size + state.tileDirty.size > 0) {
        setStatus('err', '请先保存当前修改，再添加词条');
        return;
      }
      var pseudo = {
        editor: 'fk',
        options: (affix.options || []).map(function (o) { return o.value; }),
        optionMeta: (function () {
          var m = {};
          (affix.options || []).forEach(function (o) {
            m[o.value] = {
              label: o.label,
              description: '',
              details: o.details || []
            };
          });
          return m;
        })()
      };
      openCombo(btn, pseudo, '', function (picked) {
        if (picked) addAffixLink(affix, picked);
      }, function () {});
    });
    footer.appendChild(btn);

    return footer;
  }

  function addAffixLink(affix, affixId) {
    state.saving = true;
    els.saveBtn.disabled = true;
    els.saveBtn.textContent = '保存中…';
    setStatus('idle', '正在添加词条…');

    fetch('/api/save', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        affixLink: {
          ownerKind: affix.ownerKind,
          ownerId: affix.ownerId,
          affixId: affixId
        }
      })
    })
      .then(function (resp) { return resp.json(); })
      .then(handleSaveResult)
      .catch(function (err) {
        finishSaving();
        setStatus('err', '添加词条失败：' + err.message);
      });
  }

  function buildEntityField(field, dirtyMap) {
    var wrap = document.createElement('div');
    wrap.className = 'scene-field';
    wrap.dataset.entityKey = field.key;
    if (dirtyMap.has(field.key)) wrap.classList.add('dirty');

    var label = document.createElement('span');
    label.className = 'scene-field-label';
    label.textContent = field.label || field.key;
    label.title = field.label || field.key;
    wrap.appendChild(label);

    var value = dirtyMap.has(field.key) ? dirtyMap.get(field.key).value : field.value;

    if (field.readonly || field.editor === 'readonly') {
      var readonly = document.createElement('span');
      readonly.className = 'scene-readonly';
      readonly.textContent = valueToText(value);
      readonly.title = valueToText(value);
      wrap.appendChild(readonly);
      return wrap;
    }

    var editor = field.editor || 'text';
    if (editor === 'bool') {
      var check = document.createElement('input');
      check.type = 'checkbox';
      check.className = 'scene-input';
      check.checked = entityBool(value);
      check.addEventListener('change', function () {
        setEntityValue(field, check.checked, wrap);
      });
      wrap.appendChild(check);
    } else if (editor === 'enum' || editor === 'fk' || editor === 'asset') {
      if (editor === 'asset' && valueToText(value) !== '') {
        var assetThumb = document.createElement('img');
        assetThumb.className = 'scene-asset-thumb';
        assetThumb.alt = '';
        loadThumb(valueToText(value), assetThumb);
        wrap.appendChild(assetThumb);
      }
      var btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'scene-combo-btn';
      btn.textContent = entityOptionLabel(field, value);
      btn.title = entityOptionLabel(field, value);
      btn.addEventListener('click', function (ev) {
        // 下拉挂在按钮内部，只有点到按钮本身才重开。
        if (ev.target !== btn) return;
        var pseudo = {
          editor: field.editor,
          options: (field.options || []).map(function (o) { return o.value; }),
          optionMeta: (function () {
            var m = {};
            (field.options || []).forEach(function (o) {
              m[o.value] = { label: o.label, description: '', details: o.details || [] };
            });
            return m;
          })()
        };
        var current = dirtyMap.has(field.key)
          ? dirtyMap.get(field.key).value
          : field.value;
        openCombo(btn, pseudo, valueToText(current), function (picked) {
          setEntityValue(field, picked, wrap);
          showEntity();
        }, function () {});
      });
      wrap.appendChild(btn);
    } else {
      var input = document.createElement('input');
      input.className = 'scene-input';
      if (editor === 'number') {
        input.type = 'number';
        input.step = 'any';
      } else {
        input.type = 'text';
        if (editor === 'color') input.placeholder = '#RRGGBB';
      }
      input.value = valueToText(value);
      var onInput = function () { setEntityValue(field, input.value, wrap); };
      input.addEventListener('input', onInput);
      input.addEventListener('change', onInput);
      wrap.appendChild(input);
    }
    return wrap;
  }

  function entityOptionLabel(field, value) {
    var text = valueToText(value);
    if (text === '') return '（空）';
    var options = field.options || [];
    for (var i = 0; i < options.length; i++) {
      if (valueToText(options[i].value) === text) {
        return valueToText(options[i].label) || text;
      }
    }
    return text;
  }

  function entityBool(value) {
    if (typeof value === 'boolean') return value;
    var t = String(value == null ? '' : value).trim().toLowerCase();
    return t === 'true' || t === '1' || t === 'yes' || t === '是';
  }

  function entityValuesEqual(field, value) {
    if (field.editor === 'bool') return entityBool(value) === entityBool(field.value);
    if (field.editor === 'number') {
      var okValue = value !== '' && value !== null && value !== undefined;
      var okField = field.value !== '' && field.value !== null && field.value !== undefined;
      if (okValue && okField) {
        var a = Number(field.value);
        var b = Number(value);
        if (isFinite(a) && isFinite(b)) return a === b;
      }
    }
    return valueToText(value) === valueToText(field.value);
  }

  function columnNameFor(field) {
    var src = state.sheets[field.file + '/' + field.sheet];
    if (!src) return null;
    var col = (src.columns || []).filter(function (c) {
      return c.index === field.column;
    })[0];
    return col ? col.name : null;
  }

  function setEntityValue(field, value, wrap) {
    var name = columnNameFor(field);
    if (!name) {
      setStatus('err', '找不到列：' + field.file + '/' + field.sheet + '#' + field.column);
      return;
    }
    if (entityValuesEqual(field, value)) {
      state.dirty.delete(field.key);
    } else {
      state.dirty.set(field.key, {
        file: field.file,
        sheet: field.sheet,
        row: field.row,
        column: name,
        value: value
      });
    }
    wrap.classList.toggle('dirty', state.dirty.has(field.key));
    updateDirtyUi();
  }

  // ── 表格 ───────────────────────────────────────────────
  function renderTable() {
    var source = state.activeSource;
    els.tableWrap.textContent = '';
    state.metaByKey.clear();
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
      tr.dataset.row = String(rowObj.row);
      tr.addEventListener('click', function () {
        // 行选中与单元格编辑同时发生（不阻止冒泡）。
        state.selectedRow = { key: sourceKey(source), row: rowObj.row };
        applyRowSelection(tbody, source);
      });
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
    applyRowSelection(tbody, source);
    els.tableWrap.appendChild(table);
  }

  function applyRowSelection(tbody, source) {
    var rows = tbody.querySelectorAll('tr.row-selected');
    for (var i = 0; i < rows.length; i++) rows[i].classList.remove('row-selected');
    var sel = state.selectedRow;
    if (!sel || sel.key !== sourceKey(source)) return;
    var target = tbody.querySelector('tr[data-row="' + sel.row + '"]');
    if (target) target.classList.add('row-selected');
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
    td.dataset.editor = col.editor || '';
    var key = cellKey(source, rowObj.row, col.name);
    renderCellContent(td, source, rowObj, col);
    if (state.dirty.has(key)) td.classList.add('dirty');
    td.addEventListener('click', function () {
      beginEdit(td, source, rowObj, col);
    });
    return td;
  }

  // ── 单元格中文显示与悬浮元数据 ─────────────────────────
  function own(obj, key) {
    return !!obj && Object.prototype.hasOwnProperty.call(obj, key);
  }

  function optionMetaOf(col, value) {
    if (!col || !col.optionMeta) return null;
    var key = valueToText(value);
    return own(col.optionMeta, key) ? col.optionMeta[key] : null;
  }

  function cellMeta(source, col, value) {
    var m = optionMetaOf(col, value);
    if (m) return m;
    var key = valueToText(value);
    if (source && source.rowMeta && own(source.rowMeta, key)) {
      return source.rowMeta[key];
    }
    return null;
  }

  // 单元格内容的唯一渲染入口：初始渲染与编辑结束都走这里，
  // 保证「中文标签 + 原值」、dataset 与 metaByKey 始终同步。
  function renderCellContent(td, source, rowObj, col) {
    var value = effectiveValue(rowObj, col);
    var text = valueToText(value);
    var key = cellKey(source, rowObj.row, col.name);
    var meta = cellMeta(source, col, value);

    td.textContent = '';
    td.dataset.cellKey = key;

    if (!meta) {
      delete td.dataset.meta;
      delete td.dataset.label;
      state.metaByKey.delete(key);
      td.textContent = text;
      return;
    }

    td.dataset.meta = '1';
    td.dataset.label = valueToText(meta.label);
    state.metaByKey.set(key, meta);

    if (meta.label && valueToText(meta.label) !== text) {
      var label = document.createElement('span');
      label.className = 'cell-label';
      label.textContent = valueToText(meta.label);
      var id = document.createElement('span');
      id.className = 'cell-id';
      id.textContent = text;
      td.appendChild(label);
      td.appendChild(id);
    } else {
      td.textContent = text;
    }
  }

  // ── 悬浮窗（自定义，不用原生 title） ───────────────────
  function onCellOver(ev) {
    var target = ev.target;
    var td = target && target.closest ? target.closest('td[data-meta="1"]') : null;
    if (!td || td.dataset.editing === '1') return;
    if (ev.relatedTarget && td.contains(ev.relatedTarget)) return;
    var meta = state.metaByKey.get(td.dataset.cellKey);
    if (meta) showHover(meta, ev);
  }

  function onCellOut(ev) {
    var target = ev.target;
    var td = target && target.closest ? target.closest('td[data-meta="1"]') : null;
    if (!td) return;
    if (ev.relatedTarget && td.contains(ev.relatedTarget)) return;
    hideHover();
  }

  function showHover(meta, ev) {
    var card = els.hoverCard;
    if (!card || !meta) return;
    card.textContent = '';

    var title = document.createElement('div');
    title.className = 'hover-card-title';
    title.textContent = valueToText(meta.label);
    card.appendChild(title);

    if (meta.description) {
      var desc = document.createElement('div');
      desc.className = 'hover-card-desc';
      desc.textContent = valueToText(meta.description);
      card.appendChild(desc);
    }

    var details = meta.details || [];
    if (details.length) {
      var wrap = document.createElement('div');
      wrap.className = 'hover-card-details';
      var table = document.createElement('table');
      table.className = 'hover-table';
      details.forEach(function (pair) {
        var tr = document.createElement('tr');
        var th = document.createElement('th');
        th.textContent = valueToText(pair[0]);
        var td = document.createElement('td');
        td.textContent = valueToText(pair[1]);
        tr.appendChild(th);
        tr.appendChild(td);
        table.appendChild(tr);
      });
      wrap.appendChild(table);
      card.appendChild(wrap);
    }

    card.hidden = false;
    positionHover(ev);
  }

  function positionHover(ev) {
    var card = els.hoverCard;
    var pad = 14;
    var x = ev && typeof ev.clientX === 'number' ? ev.clientX : 0;
    var y = ev && typeof ev.clientY === 'number' ? ev.clientY : 0;
    card.style.left = '0px';
    card.style.top = '0px';
    var w = card.offsetWidth;
    var h = card.offsetHeight;
    var left = x + pad;
    var top = y + pad;
    if (left + w > window.innerWidth - 8) left = Math.max(8, x - w - pad);
    if (top + h > window.innerHeight - 8) top = Math.max(8, window.innerHeight - h - 8);
    card.style.left = Math.round(left) + 'px';
    card.style.top = Math.round(top) + 'px';
  }

  function hideHover() {
    var card = els.hoverCard;
    if (!card || card.hidden) return;
    card.hidden = true;
    card.textContent = '';
  }

  // ── 模型缩略图（资源路径 → dataURL，结果由 thumbs.js 缓存） ──
  function loadThumb(path, img) {
    if (!window.EditorThumbs) return;
    window.EditorThumbs.thumb(path).then(function (src) {
      if (src) img.src = src;
    }).catch(function () {});
  }

  // ── 自定义下拉（fk / enum）：原生 select 无法给选项挂悬浮窗 ──
  function openCombo(td, col, currentText, onPick, onCancel) {
    var rect = td.getBoundingClientRect();

    var combo = document.createElement('div');
    combo.className = 'combo';
    combo.tabIndex = -1;

    var currentMeta = optionMetaOf(col, currentText);
    var display = document.createElement('div');
    display.className = 'combo-display';
    var displayLabel = document.createElement('span');
    displayLabel.className = 'combo-display-label';
    displayLabel.textContent = currentText === ''
      ? '（空）'
      : (currentMeta && currentMeta.label ? currentMeta.label : currentText);
    display.appendChild(displayLabel);
    if (currentText !== '') {
      var displayId = document.createElement('span');
      displayId.className = 'combo-display-id';
      displayId.textContent = currentText;
      display.appendChild(displayId);
    }
    combo.appendChild(display);

    var items = [{ value: '', label: '（空）', meta: null }];
    var hasCurrent = currentText === '';
    (col.options || []).forEach(function (option) {
      var v = String(option);
      var m = optionMetaOf(col, v);
      items.push({ value: v, label: (m && m.label) || v, meta: m });
      if (v === currentText) hasCurrent = true;
    });
    if (!hasCurrent) {
      items.push({
        value: currentText,
        label: (col.editor === 'fk' ? '（不存在：' : '（当前值：') + currentText + '）',
        meta: null
      });
    }

    var filter = null;
    if ((col.options || []).length > 12) {
      filter = document.createElement('input');
      filter.className = 'combo-filter';
      filter.type = 'text';
      filter.placeholder = '过滤标签 / id…';
      combo.appendChild(filter);
    }

    var listEl = document.createElement('div');
    listEl.className = 'combo-list';
    combo.appendChild(listEl);

    var visible = [];
    var activeIndex = -1;
    var closed = false;
    var removeDocListener = null;

    function close() {
      if (closed) return;
      closed = true;
      hideHover();
      if (removeDocListener) removeDocListener();
      if (combo.parentNode) combo.parentNode.removeChild(combo);
    }

    function pick(item) {
      if (closed) return;
      var value = item.value;
      close();
      onPick(value);
    }

    function cancel() {
      if (closed) return;
      close();
      onCancel();
    }

    function updateActive(scroll) {
      var nodes = listEl.children;
      for (var i = 0; i < nodes.length; i++) {
        nodes[i].classList.toggle('active', i === activeIndex);
      }
      if (scroll && activeIndex >= 0 && nodes[activeIndex]) {
        nodes[activeIndex].scrollIntoView({ block: 'nearest' });
      }
    }

    function renderList() {
      var q = filter ? filter.value.trim().toLowerCase() : '';
      listEl.textContent = '';
      visible = [];
      items.forEach(function (item) {
        if (q) {
          var hay = (item.label + ' ' + item.value).toLowerCase();
          if (hay.indexOf(q) === -1) return;
        }
        visible.push(item);
        var opt = document.createElement('div');
        opt.className = 'combo-option';
        if (col.editor === 'asset' && item.value) {
          var thumb = document.createElement('img');
          thumb.className = 'combo-option-thumb';
          thumb.alt = '';
          loadThumb(item.value, thumb);
          opt.appendChild(thumb);
        }
        var lab = document.createElement('span');
        lab.className = 'combo-option-label';
        lab.textContent = item.label;
        var id = document.createElement('span');
        id.className = 'combo-option-id';
        id.textContent = item.value;
        opt.appendChild(lab);
        opt.appendChild(id);
        opt.addEventListener('mousedown', function (ev) { ev.preventDefault(); });
        opt.addEventListener('click', function (ev) {
          ev.stopPropagation();
          pick(item);
        });
        opt.addEventListener('mouseenter', function (ev) {
          if (item.meta) showHover(item.meta, ev);
          else hideHover();
        });
        opt.addEventListener('mouseleave', hideHover);
        listEl.appendChild(opt);
      });
      activeIndex = visible.length ? 0 : -1;
      updateActive(false);
    }

    function onKey(ev) {
      if (ev.key === 'ArrowDown') {
        ev.preventDefault();
        if (visible.length) {
          activeIndex = (activeIndex + 1) % visible.length;
          updateActive(true);
        }
      } else if (ev.key === 'ArrowUp') {
        ev.preventDefault();
        if (visible.length) {
          activeIndex = (activeIndex - 1 + visible.length) % visible.length;
          updateActive(true);
        }
      } else if (ev.key === 'Enter') {
        ev.preventDefault();
        if (visible.length && activeIndex >= 0) pick(visible[activeIndex]);
      } else if (ev.key === 'Escape') {
        ev.preventDefault();
        ev.stopPropagation();
        cancel();
      }
    }

    function onDocDown(ev) {
      if (!combo.contains(ev.target)) cancel();
    }

    combo.addEventListener('keydown', onKey);
    if (filter) filter.addEventListener('input', renderList);
    renderList();

    td.appendChild(combo);
    var left = Math.round(rect.left);
    var top = Math.round(rect.bottom);
    combo.style.minWidth = Math.round(Math.max(rect.width, 180)) + 'px';
    combo.style.left = left + 'px';
    combo.style.top = top + 'px';

    var w = combo.offsetWidth;
    var h = combo.offsetHeight;
    if (left + w > window.innerWidth - 8) {
      left = Math.max(8, window.innerWidth - w - 8);
      combo.style.left = left + 'px';
    }
    if (top + h > window.innerHeight - 8) {
      top = Math.max(8, rect.top - h);
      combo.style.top = top + 'px';
    }

    removeDocListener = function () {
      document.removeEventListener('mousedown', onDocDown, true);
    };
    window.setTimeout(function () {
      if (!closed) document.addEventListener('mousedown', onDocDown, true);
    }, 0);

    var focusEl = filter || combo;
    focusEl.focus();

    return { cleanup: close, focus: focusEl };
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
  function addOption(parent, value, text) {
    var opt = document.createElement('option');
    opt.value = value;
    opt.textContent = text;
    parent.appendChild(opt);
  }

  function normalizeHex(text) {
    return /^#[0-9a-fA-F]{6}$/.test(text) ? text.toUpperCase() : '';
  }

  function beginEdit(td, source, rowObj, col) {
    if (td.dataset.editing === '1') return;

    var key = cellKey(source, rowObj.row, col.name);
    var original = rowObj.values[col.index - 1];
    var currentText = valueToText(effectiveValue(rowObj, col));
    var editor = col.editor || 'text';

    td.dataset.editing = '1';
    td.textContent = '';

    var cancelled = false;
    var focusEl = null;
    var closeCombo = null;
    var readValue = function () { return currentText; };

    function finish(commit) {
      if (td.dataset.editing !== '1') return;
      td.dataset.editing = '';
      if (closeCombo) {
        var cleanup = closeCombo;
        closeCombo = null;
        cleanup();
      }

      if (!commit) {
        renderCellContent(td, source, rowObj, col);
        return;
      }
      commitEdit(source, rowObj, col, original, readValue());
      renderCellContent(td, source, rowObj, col);
      td.classList.toggle('dirty', state.dirty.has(key));
      updateDirtyUi();
    }

    function attachInput(input) {
      focusEl = focusEl || input;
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

    if (editor === 'bool') {
      var boolSelect = document.createElement('select');
      boolSelect.className = 'cell-input';
      addOption(boolSelect, '', '（空）');
      addOption(boolSelect, 'true', 'true');
      addOption(boolSelect, 'false', 'false');
      var boolText = currentText.trim().toLowerCase();
      boolSelect.value = (boolText === 'true' || boolText === 'false') ? boolText : '';
      readValue = function () { return boolSelect.value; };
      td.appendChild(boolSelect);
      attachInput(boolSelect);
    } else if (editor === 'enum' || editor === 'fk' || editor === 'asset') {
      // 自定义 combobox：原生 select 无法给选项挂悬浮窗。
      var comboValue = currentText;
      readValue = function () { return comboValue; };
      var comboApi = openCombo(td, col, currentText, function (value) {
        comboValue = value;
        finish(true);
      }, function () {
        finish(false);
      });
      closeCombo = comboApi.cleanup;
      focusEl = comboApi.focus;
    } else if (editor === 'ref-list') {
      var listId = 'ref-options-' + (++listSeq);
      var refInput = document.createElement('input');
      refInput.className = 'cell-input';
      refInput.type = 'text';
      refInput.value = currentText;
      refInput.placeholder = '英文逗号分隔';
      refInput.setAttribute('list', listId);
      var datalist = document.createElement('datalist');
      datalist.id = listId;
      (col.options || []).forEach(function (option) {
        addOption(datalist, String(option), String(option));
      });
      readValue = function () { return refInput.value; };
      td.appendChild(refInput);
      td.appendChild(datalist);
      attachInput(refInput);
      focusEl = refInput;
    } else if (editor === 'color') {
      var colorInput = document.createElement('input');
      colorInput.className = 'cell-input';
      colorInput.type = 'color';
      colorInput.value = normalizeHex(currentText) || '#000000';
      var colorChanged = false;
      var colorCleared = false;
      colorInput.addEventListener('input', function () { colorChanged = true; });
      readValue = function () {
        if (colorCleared) return '';
        if (!colorChanged) return currentText; // 未动取色器 → 保留原值（含空/非法）
        return colorInput.value.toUpperCase();
      };
      var clearBtn = document.createElement('button');
      clearBtn.type = 'button';
      clearBtn.className = 'cell-input color-clear';
      clearBtn.textContent = '清空';
      clearBtn.addEventListener('mousedown', function (ev) {
        ev.preventDefault(); // 别让取色器先失焦提交
        colorCleared = true;
        finish(true);
      });
      td.appendChild(colorInput);
      td.appendChild(clearBtn);
      attachInput(colorInput);
      focusEl = colorInput;
    } else {
      var input = document.createElement('input');
      input.className = 'cell-input';
      input.type = isNumeric(col.type) ? 'number' : 'text';
      if (isNumeric(col.type)) input.step = 'any';
      input.value = currentText;
      readValue = function () { return input.value; };
      td.appendChild(input);
      attachInput(input);
      focusEl = input;
    }

    focusEl.focus();
    if (focusEl.select && focusEl.tagName === 'INPUT' && focusEl.type !== 'color') {
      focusEl.select();
    }
  }

  var listSeq = 0;

  function commitEdit(source, rowObj, col, original, entered) {
    var key = cellKey(source, rowObj.row, col.name);
    if (cellValuesEqual(col.type, original, entered, col.editor)) {
      state.dirty.delete(key);
      return;
    }
    var value = entered;
    if (value === '' && (isNumeric(col.type) || col.editor === 'bool')) {
      value = null; // 清空数字 / bool 单元格 → 让后端置空
    }
    state.dirty.set(key, {
      file: source.file,
      sheet: source.sheet,
      row: rowObj.row,
      column: col.name,
      value: value
    });
  }

  function cellValuesEqual(type, original, entered, editor) {
    var a = valueToText(original);
    var b = valueToText(entered);
    if (editor === 'bool') {
      return a.trim().toLowerCase() === b.trim().toLowerCase();
    }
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

  function sourceKey(source) {
    return (source.file || '') + '/' + (source.sheet || '');
  }

  function valueToText(value) {
    if (value === null || value === undefined) return '';
    return String(value);
  }

  // ── 保存 ───────────────────────────────────────────────
  function updateDirtyUi() {
    var n = state.dirty.size + state.sceneDirty.size + state.tileDirty.size
      + state.systemDirty.size;
    els.dirtyCount.textContent = '未保存 ' + n + ' 处';
    els.saveBtn.disabled = n === 0 || state.saving;
    els.publishBtn.disabled = state.saving || state.publishing;
  }

  function save() {
    var hasEdits = state.dirty.size > 0;
    var hasScene = state.sceneDirty.size > 0;
    var hasTiles = state.tileDirty.size > 0;
    var hasSystem = state.systemDirty.size > 0;
    if (state.saving || (!hasEdits && !hasScene && !hasTiles && !hasSystem)) {
      return Promise.resolve(false);
    }

    var payload = {};
    if (hasEdits) {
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
      payload.edits = edits;
      payload.generate = true;
    }
    if (hasScene) {
      var sceneEdits = [];
      state.sceneDirty.forEach(function (value, path) {
        sceneEdits.push({ path: path, value: value });
      });
      payload.sceneEdits = sceneEdits;
    }
    if (hasTiles) {
      var tileEdits = [];
      state.tileDirty.forEach(function (value, path) {
        tileEdits.push({ path: path, value: value });
      });
      payload.tileEdits = tileEdits;
    }
    if (hasSystem) {
      var systemEdits = [];
      state.systemDirty.forEach(function (value, path) {
        // 数字输入框给的是字符串；空串保持原样交给服务端报错，其余转成数字。
        systemEdits.push({ path: path, value: value === '' ? value : Number(value) });
      });
      payload.systemEdits = systemEdits;
    }

    state.saving = true;
    els.saveBtn.disabled = true;
    els.saveBtn.textContent = '保存中…';
    setStatus('idle', '保存中…');

    return fetch('/api/save', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(payload)
    })
      .then(function (resp) { return resp.json(); })
      .then(handleSaveResult)
      .catch(function (err) {
        finishSaving();
        setStatus('err', '保存请求失败：' + err.message);
        return false;
      });
  }

  function handleSaveResult(result) {
    if (result && result.ok) {
      setStatus('ok', '保存成功：' + (result.output || ''));
      state.dirty.clear();
      state.sceneDirty.clear();
      state.tileDirty.clear();
      state.systemDirty.clear();
      var snapshot = {
        mode: state.mode,
        familyId: state.activeFamilyId,
        entityId: state.activeEntityId,
        categoryId: state.activeCategoryId,
        source: state.activeSource
          ? { file: state.activeSource.file, sheet: state.activeSource.sheet }
          : null,
        search: state.search
      };
      return loadModel().then(function () {
        restoreAfterRefresh(snapshot);
        finishSaving();
        return true;
      }).catch(function () {
        finishSaving();
        return true;
      });
    }

    setStatus(
      'err',
      saveErrorMessage(result),
      result && result.output ? result.output : '',
      (result && result.errors) || []
    );
    finishSaving();
    return false;
  }

  function saveErrorMessage(result) {
    if (!result) return '保存失败：服务无响应';
    if (result.error) return '保存失败：' + result.error;
    if (result.stage === 'validate') return '保存失败：校验未通过（磁盘已还原）';
    if (result.stage === 'generate') return '保存失败：生成失败（磁盘已还原）';
    return '保存失败';
  }

  function publish() {
    if (state.saving || state.publishing) return;
    var dirty = state.dirty.size + state.sceneDirty.size + state.tileDirty.size
      + state.systemDirty.size;
    if (!window.confirm('将提交 data/excel 与 config 的数据改动，推送到 GitHub，并在 Windows 侧拉取编译。继续？')) return;
    state.publishing = true;
    els.publishBtn.textContent = '同步中…';
    updateDirtyUi();
    var before = dirty > 0 ? save() : Promise.resolve(true);
    before
      .then(function (saved) {
        if (!saved) throw new Error('保存未通过，已停止同步');
        return fetch('/api/publish', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({})
        });
      })
      .then(function (resp) { return resp.json(); })
      .then(function (result) {
        if (result && result.ok) {
          setStatus('ok', '同步成功：' + lastLine(result.output || ''));
        } else {
          setStatus('err', '同步失败（' + ((result && result.stage) || '?') + '）：'
            + ((result && (result.error || result.output)) || '服务无响应'));
        }
      })
      .catch(function (err) {
        setStatus('err', '同步请求失败：' + err.message);
      })
      .then(function () {
        state.publishing = false;
        els.publishBtn.textContent = '同步远端';
        updateDirtyUi();
      });
  }

  function lastLine(text) {
    var lines = String(text || '').split('\n');
    for (var i = lines.length - 1; i >= 0; i--) {
      if (lines[i].trim() !== '') return lines[i].trim();
    }
    return '';
  }

  function finishSaving() {
    state.saving = false;
    els.saveBtn.textContent = '保存';
    updateDirtyUi();
  }

  function restoreAfterRefresh(snapshot) {
    if (snapshot.mode === 'entity' && state.entities[snapshot.familyId]) {
      var fam = state.entities[snapshot.familyId];
      state.mode = 'entity';
      state.activeFamilyId = snapshot.familyId;
      var entityId = snapshot.entityId;
      if (!(entityId && fam.forms && fam.forms[entityId])) {
        entityId = (fam.list && fam.list[0]) ? fam.list[0].id
          : (Object.keys(fam.forms || {})[0] || null);
      }
      state.activeEntityId = entityId || null;
      renderTabs();
      renderEntityList();
      showEntity();
      return;
    }

    state.mode = 'category';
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
  function setStatus(kind, text, output, errors) {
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

    if (errors && errors.length) {
      var list = document.createElement('div');
      list.className = 'error-list';
      errors.forEach(function (err) {
        var btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'error-item';
        btn.textContent = err.file + ' / ' + err.sheet +
          ' 第' + err.row + '行' + err.column + '列：' + err.message;
        btn.addEventListener('click', function () { locateError(err); });
        list.appendChild(btn);
      });
      els.status.appendChild(list);
    }
  }

  // ── 错误定位 ───────────────────────────────────────────
  function locateError(err) {
    if (state.mode === 'entity') {
      locateEntityError(err);
      return;
    }
    var cat = null;
    var source = null;
    for (var i = 0; i < state.categories.length && !source; i++) {
      var candidate = state.categories[i];
      for (var j = 0; j < candidate.sources.length; j++) {
        var src = candidate.sources[j];
        if (src.file === err.file && src.sheet === err.sheet) {
          cat = candidate;
          source = src;
          break;
        }
      }
    }
    if (!source) {
      locateEntityError(err);
      return;
    }

    state.activeCategoryId = cat.id;
    state.search = '';
    els.search.value = '';
    state.activeSource = source;
    renderTabs();
    renderSources(cat);
    showSource();

    var tr = els.tableWrap.querySelector('tr[data-row="' + err.row + '"]');
    if (!tr) return;
    tr.scrollIntoView({ block: 'center' });
    tr.classList.add('error-row');
    window.setTimeout(function () { tr.classList.remove('error-row'); }, 2000);
  }

  function locateEntityError(err) {
    var hit = null;
    familyIds().forEach(function (fid) {
      if (hit) return;
      var fam = state.entities[fid];
      if (!fam || !fam.forms) return;
      Object.keys(fam.forms).forEach(function (eid) {
        if (hit) return;
        var form = fam.forms[eid];
        (form.sections || []).forEach(function (section) {
          if (hit) return;
          (section.fields || []).forEach(function (field) {
            if (hit) return;
            if (field.file === err.file && field.sheet === err.sheet &&
                field.row === err.row) {
              hit = { family: fid, entity: eid, field: field };
            }
          });
        });
      });
    });
    if (!hit) return;

    selectFamily(hit.family);
    selectEntity(hit.entity);

    var nodes = els.sceneForm.querySelectorAll('[data-entity-key]');
    var target = null;
    for (var i = 0; i < nodes.length; i++) {
      if (nodes[i].dataset.entityKey === hit.field.key) {
        target = nodes[i];
        break;
      }
    }
    if (!target) return;
    target.scrollIntoView({ block: 'center' });
    target.classList.add('error-field');
    window.setTimeout(function () { target.classList.remove('error-field'); }, 2000);
  }

  // ── 事件 ───────────────────────────────────────────────
  function bindEvents() {
    els.saveBtn.addEventListener('click', save);
    els.publishBtn.addEventListener('click', publish);
    els.search.addEventListener('input', onSearch);
    if (els.advancedToggle) {
      els.advancedToggle.addEventListener('change', onAdvancedToggle);
    }

    // 悬浮窗：表格单元格 + 下拉选项共用同一个 #hover-card。
    els.tableWrap.addEventListener('mouseover', onCellOver);
    els.tableWrap.addEventListener('mouseout', onCellOut);
    document.addEventListener('scroll', function () {
      if (els.hoverCard && !els.hoverCard.hidden) hideHover();
    }, true);

    document.addEventListener('keydown', function (ev) {
      if (ev.key === 'Escape') hideHover();
      if ((ev.ctrlKey || ev.metaKey) && (ev.key === 's' || ev.key === 'S')) {
        ev.preventDefault();
        save();
      }
    });

    window.addEventListener('beforeunload', function (ev) {
      if (state.dirty.size > 0 || state.sceneDirty.size > 0 || state.tileDirty.size > 0
          || state.systemDirty.size > 0) {
        ev.preventDefault();
        ev.returnValue = '';
      }
    });
  }

  boot();
})();