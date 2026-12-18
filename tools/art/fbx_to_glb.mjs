/**
 * fbx_to_glb.mjs —— 把一个 FBX 模型转成 GLB（headless Node，无浏览器/无 GPU）。
 *
 * 用途（T264）：第三方素材库 `素材/` 未随仓库分发，干净检出没有运行期模型。
 * 为了让「测试人物 first_hero → hero_humanoid.glb」的绑定链在任何机器上都能复现，
 * 用一个 CC0 替身模型（Quaternius「Cube Guy Character」）经本脚本转成
 * `assets/models/hero_humanoid.glb` 并入库（见 tools/art/README_STANDIN_HERO.md）。
 * 原版素材恢复后，`tools/art/normalize_models.py` 会覆盖同名文件。
 *
 * 依赖（脚本本身不入依赖清单；请在临时目录安装后运行）：
 *   npm i three@0.160.1
 *   （three 的 examples/jsm 里带 FBXLoader / GLTFExporter；版本锁 0.160.1 与替身模型转换时一致）
 *
 * 用法：
 *   node tools/art/fbx_to_glb.mjs <in.fbx> [out.glb] [scale]
 *   例：node tools/art/fbx_to_glb.mjs "Cube Guy Character.fbx" assets/models/hero_humanoid.glb 0.0067
 *
 * 行为：
 *   - 在 Node 里补齐 three 加载器/导出器需要的浏览器 API（window / self / URL.createObjectURL / FileReader）；
 *   - 不尝试解码贴图（Node 没有 DOM Image/canvas），解析完直接剥掉所有贴图槽，导出纯几何 + 骨骼动画；
 *   - 动画片段名归一化为最后一段（"CharacterArmature|...|Idle" → "Idle"）；
 *   - 可选统一缩放（施加在根组上；动画是骨骼局部量，不受影响）；
 *   - 以二进制 GLB 写出（trs:true，保留 T/R/S 通道与蒙皮）。
 */
import fs from 'node:fs';
import * as THREE from 'three';
import { FBXLoader } from 'three/examples/jsm/loaders/FBXLoader.js';
import { GLTFExporter } from 'three/examples/jsm/exporters/GLTFExporter.js';

// ---------- Node polyfills for browser-only APIs used by three loaders/exporters ----------
globalThis.window = globalThis;
globalThis.self = globalThis;
if (typeof globalThis.URL.createObjectURL !== 'function') {
  globalThis.URL.createObjectURL = () => 'blob:node-polyfill';
}
if (typeof globalThis.FileReader === 'undefined') {
  globalThis.FileReader = class FileReaderPolyfill {
    constructor() { this.result = null; this.onloadend = null; this.onerror = null; }
    readAsArrayBuffer(blob) {
      blob.arrayBuffer().then((buf) => { this.result = buf; this.onloadend && this.onloadend(); })
        .catch((e) => { this.onerror && this.onerror(e); });
    }
    readAsDataURL(blob) {
      blob.arrayBuffer().then((buf) => {
        this.result = `data:${blob.type || 'application/octet-stream'};base64,${Buffer.from(buf).toString('base64')}`;
        this.onloadend && this.onloadend();
      }).catch((e) => { this.onerror && this.onerror(e); });
    }
  };
}
// 不解码贴图：保留占位 Texture 对象，解析后统一剥掉所有贴图槽。
THREE.TextureLoader.prototype.load = function () { return new THREE.Texture(); };

// ---------- args ----------
const inPath = process.argv[2];
const outPath = process.argv[3] || 'out.glb';
const scaleArg = process.argv[4] ? parseFloat(process.argv[4]) : 1;
if (!inPath) {
  console.error('usage: node fbx_to_glb.mjs <in.fbx> [out.glb] [scale]');
  process.exit(2);
}
if (!Number.isFinite(scaleArg) || scaleArg <= 0) {
  console.error('scale must be a positive number, got:', process.argv[4]);
  process.exit(2);
}
if (!fs.existsSync(inPath)) {
  console.error('input not found:', inPath);
  console.error('usage: node fbx_to_glb.mjs <in.fbx> [out.glb] [scale]');
  process.exit(2);
}

// ---------- load FBX ----------
const buf = fs.readFileSync(inPath);
const ab = buf.buffer.slice(buf.byteOffset, buf.byteOffset + buf.byteLength);
const root = new FBXLoader().parse(ab, '');

// 剥贴图（headless 解不了）并清理只对 shader 有意义的属性。
root.traverse((o) => {
  if (!o.material) return;
  const mats = Array.isArray(o.material) ? o.material : [o.material];
  for (const m of mats) {
    for (const k of ['map', 'normalMap', 'roughnessMap', 'metalnessMap', 'emissiveMap', 'aoMap', 'alphaMap', 'bumpMap', 'specularMap']) {
      if (m[k]) { m[k].dispose && m[k].dispose(); m[k] = null; }
    }
    m.needsUpdate = true;
  }
});

// 动画名归一化："CharacterArmature|CharacterArmature|CharacterArmature|Idle" -> "Idle"
for (const clip of root.animations) {
  const parts = clip.name.split('|');
  clip.name = parts[parts.length - 1].trim();
}

// 可选统一缩放（施加在根组；动画是骨骼局部量，不受影响）
if (scaleArg !== 1) root.scale.setScalar(scaleArg);

root.updateMatrixWorld(true);

console.log('clips:', root.animations.map(c => `${c.name}(${c.duration.toFixed(3)}s)`).join(', '));

// ---------- export GLB ----------
const exporter = new GLTFExporter();
exporter.parse(
  root,
  (result) => {
    if (!(result instanceof ArrayBuffer)) {
      console.error('expected ArrayBuffer from binary export, got', result && result.constructor && result.constructor.name);
      process.exit(3);
    }
    const outBuf = Buffer.from(result);
    try {
      fs.writeFileSync(outPath, outBuf);
    } catch (e) {
      console.error('write failed:', outPath, e && e.message ? e.message : e);
      process.exit(1);
    }
    // 写后自检：产物必须真的落在磁盘上且非空。缺失时静默回退是最难查的一类故障。
    if (!fs.existsSync(outPath) || fs.statSync(outPath).size <= 0) {
      console.error('write verification failed: file missing or empty:', outPath);
      process.exit(1);
    }
    console.log('wrote', outPath, outBuf.length, 'bytes');
  },
  (err) => { console.error('GLTFExporter error:', err); process.exit(4); },
  { binary: true, animations: root.animations, trs: true, onlyVisible: false, includeCustomExtensions: false }
);