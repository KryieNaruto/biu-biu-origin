/* 模型缩略图：three.js 离屏渲染 res:// 资产路径 → PNG dataURL。结果按路径缓存（含 Promise）。 */
import * as THREE from 'three';
import { GLTFLoader } from './vendor/loaders/GLTFLoader.js';

(function () {
  'use strict';

  var SIZE = 96;
  var renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, preserveDrawingBuffer: true });
  renderer.setSize(SIZE, SIZE, false);
  renderer.setClearAlpha(0);
  renderer.outputColorSpace = THREE.SRGBColorSpace;

  var loader = new GLTFLoader();
  var cache = new Map();

  function assetUrl(path) {
    return String(path).replace(/^res:\/\//, '/');
  }

  function disposeScene(scene) {
    scene.traverse(function (obj) {
      if (obj.geometry) obj.geometry.dispose();
      var mats = obj.material ? (Array.isArray(obj.material) ? obj.material : [obj.material]) : [];
      mats.forEach(function (mat) {
        Object.keys(mat).forEach(function (key) {
          var val = mat[key];
          if (val && val.isTexture) val.dispose();
        });
        mat.dispose();
      });
    });
    while (scene.children.length) scene.remove(scene.children[0]);
  }

  function renderModel(gltf) {
    var scene = new THREE.Scene();
    var model = gltf.scene;

    var box = new THREE.Box3().setFromObject(model);
    var size = box.getSize(new THREE.Vector3());
    var maxDim = Math.max(size.x, size.y, size.z) || 1;
    model.scale.multiplyScalar(1 / maxDim);
    model.updateMatrixWorld(true);

    // 缩放后重新求包围盒，保证正好居中在原点。
    box.setFromObject(model);
    var center = box.getCenter(new THREE.Vector3());
    model.position.sub(center);

    scene.add(model);
    scene.add(new THREE.HemisphereLight(0xffffff, 0x444444, 2.0));
    var dir = new THREE.DirectionalLight(0xffffff, 2.0);
    dir.position.set(1, 2, 1);
    scene.add(dir);

    var camera = new THREE.PerspectiveCamera(30, 1, 0.01, 100);
    camera.position.set(0, 0.25, 2.2);
    camera.lookAt(0, 0, 0);

    renderer.render(scene, camera);
    var dataUrl = renderer.domElement.toDataURL('image/png');
    disposeScene(scene);
    return dataUrl;
  }

  function thumb(path) {
    if (!path) return Promise.resolve(null);
    if (cache.has(path)) return cache.get(path);
    var promise = loader.loadAsync(assetUrl(path))
      .then(function (gltf) { return renderModel(gltf); })
      .catch(function () { return null; });
    cache.set(path, promise);
    return promise;
  }

  window.EditorThumbs = { thumb: thumb };
  console.info('[thumbs] ready');
})();