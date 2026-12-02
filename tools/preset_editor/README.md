# 预设编辑器（tools/preset_editor）

浏览器里集中调整 `data/excel/characters.xlsx` 与 `data/excel/combat.xlsx` 的全部预设参数。
真源仍是这两份 xlsx：编辑器只负责「读表 → 改单元格 → 校验 → 重新生成」，不引入第二份数据。

当前为 **T111 底座**：模型、原子保存、五页签分组、健康检查与占位页。完整编辑界面在 T112。

## 依赖

- Python 3.9+
- `openpyxl`（系统 Python 没有，请用 DSH 自带 Python，见 `tools/data_pipeline/README.md`）

## 启动

WSL / Linux：

```bash
python3 tools/preset_editor/server.py
# 或
bash tools/preset_editor/start.sh --port 8765
```

Windows（项目根目录下）：

```powershell
$py = "E:\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe"
& $py -B tools\preset_editor\server.py
```

默认监听 `http://127.0.0.1:8765`，浏览器打开即可。可用 `--host` / `--port` 改监听地址。

## 自检

```bash
python3 tools/preset_editor/server.py --selftest
```

检查：两个工作簿共 18 张 Sheet、五页签全覆盖；做一次合法编辑（`Characters` 第 6 行
`HitRadius` +0.01）并断言校验器输出 `OK:`；再做一次非法编辑（`BasePackage` 指向不存在的
数值包）并断言文件被逐字节还原。自检结束后磁盘内容与开始时一致（含 `data/generated/`）。

## 保存语义（原子）

`POST /api/save` 的 `{edits:[{file, sheet, row, column, value}], generate:true}` 依次执行：

1. 备份本次触及的 xlsx 与 `data/generated/*.json`；
2. 按表头第 2 行类型转换后写单元格；
3. 跑 `validate_content_xlsx.py`；
4. 绿 → 跑 `gen_content_json.py`（`generate:false` 时跳过）；
5. 任一步失败 → 还原全部备份字节，返回失败原因（`stage` 标明是校验还是生成）。

因此磁盘上不会留下「半坏的表」。

## API

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/api/health` | `{ok:true}` |
| GET | `/api/model` | 五页签及其来源 Sheet 的 columns/rows；scene 附带 `tile_catalog.json` 原文 |
| POST | `/api/save` | 原子保存，见上 |
| GET | 其它 | `static/` 下的静态文件，`/` 返回 `index.html` |