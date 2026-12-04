/**
 * The creator's own studio: a warm, soft backdrop, a round floor that fades out, a key light with
 * soft shadows, a cool fill, a rim from behind, and a little room light for reflections. The world
 * is not drawn while the creator is open.
 */
import * as THREE from "three";
import { RoomEnvironment } from "three/addons/environments/RoomEnvironment.js";

export type Studio = {
  scene: THREE.Scene;
  /** Where the figure is placed (turned by the turntable). */
  stand: THREE.Group;
  /** Props for poses: a stool for "sit", a low bench for "lie". */
  stool: THREE.Object3D;
  bench: THREE.Object3D;
  dispose(): void;
};

function floorTexture(): THREE.CanvasTexture {
  const size = 256;
  const canvas = document.createElement("canvas");
  canvas.width = size;
  canvas.height = size;
  const ctx = canvas.getContext("2d");
  if (ctx) {
    const g = ctx.createRadialGradient(size / 2, size / 2, 0, size / 2, size / 2, size / 2);
    g.addColorStop(0, "rgba(236, 224, 208, 1)");
    g.addColorStop(0.55, "rgba(228, 214, 196, 0.85)");
    g.addColorStop(1, "rgba(228, 214, 196, 0)");
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, size, size);
  }
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  return texture;
}

export function createStudio(renderer: THREE.WebGLRenderer): Studio {
  const scene = new THREE.Scene();
  const owned: { dispose(): void }[] = [];

  // Backdrop: a large sphere shaded from a warm floor tone up to a pale, slightly cool top.
  const backdrop = new THREE.ShaderMaterial({
    side: THREE.BackSide,
    depthWrite: false,
    uniforms: {
      uLow: { value: new THREE.Color("#d9c7b2") },
      uHigh: { value: new THREE.Color("#eef0ee") },
    },
    vertexShader: `
      varying vec3 vPos;
      void main() {
        vPos = position;
        gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
      }
    `,
    fragmentShader: `
      varying vec3 vPos;
      uniform vec3 uLow;
      uniform vec3 uHigh;
      void main() {
        float h = clamp(normalize(vPos).y * 0.9 + 0.35, 0.0, 1.0);
        gl_FragColor = vec4(mix(uLow, uHigh, smoothstep(0.0, 1.0, h)), 1.0);
      }
    `,
  });
  const sky = new THREE.Mesh(new THREE.SphereGeometry(30, 32, 16), backdrop);
  sky.frustumCulled = false;
  scene.add(sky);
  owned.push(sky.geometry, backdrop);

  const pmrem = new THREE.PMREMGenerator(renderer);
  const room = new RoomEnvironment();
  const env = pmrem.fromScene(room, 0.04).texture;
  // (The room is only drawn into the environment map: its meshes are let go at once.)
  room.dispose();
  pmrem.dispose();
  scene.environment = env;
  scene.environmentIntensity = 0.45;
  owned.push(env);

  const floorMap = floorTexture();
  const floor = new THREE.Mesh(
    new THREE.CircleGeometry(2.4, 64),
    new THREE.MeshStandardMaterial({ map: floorMap, transparent: true, roughness: 0.9, metalness: 0, depthWrite: false }),
  );
  floor.rotation.x = -Math.PI / 2;
  floor.receiveShadow = true;
  scene.add(floor);
  owned.push(floor.geometry, floor.material as THREE.Material, floorMap);

  // A shadow catcher under the figure (the faded floor itself takes no shadow well when transparent).
  const catcher = new THREE.Mesh(new THREE.CircleGeometry(1.6, 48), new THREE.ShadowMaterial({ opacity: 0.22 }));
  catcher.rotation.x = -Math.PI / 2;
  catcher.position.y = 0.001;
  catcher.receiveShadow = true;
  scene.add(catcher);
  owned.push(catcher.geometry, catcher.material as THREE.Material);

  scene.add(new THREE.HemisphereLight("#fff6ea", "#b49c84", 0.55));
  const key = new THREE.DirectionalLight("#fff1de", 1.5);
  key.position.set(2.2, 4.2, 3.4);
  key.castShadow = true;
  key.shadow.mapSize.set(1024, 1024);
  key.shadow.camera.left = -1.4;
  key.shadow.camera.right = 1.4;
  key.shadow.camera.top = 2.2;
  key.shadow.camera.bottom = -0.4;
  key.shadow.camera.near = 0.5;
  key.shadow.camera.far = 12;
  key.shadow.bias = -0.0004;
  key.shadow.normalBias = 0.02;
  scene.add(key);
  const fill = new THREE.DirectionalLight("#dfe8ff", 0.45);
  fill.position.set(-3, 2.2, 2.6);
  scene.add(fill);
  const rim = new THREE.DirectionalLight("#ffe2c0", 0.7);
  rim.position.set(-1.2, 3.2, -3.5);
  scene.add(rim);
  owned.push({ dispose: () => key.shadow.map?.dispose() });

  const stand = new THREE.Group();
  stand.name = "stand";
  scene.add(stand);

  const prop = new THREE.MeshStandardMaterial({ color: "#a98a6d", roughness: 0.7 });
  owned.push(prop);
  const stool = new THREE.Group();
  const seat = new THREE.Mesh(new THREE.CylinderGeometry(0.2, 0.2, 0.05, 32), prop);
  seat.position.y = 0.435;
  const leg = new THREE.Mesh(new THREE.CylinderGeometry(0.035, 0.05, 0.41, 12), prop);
  leg.position.y = 0.205;
  for (const m of [seat, leg]) {
    m.castShadow = true;
    m.receiveShadow = true;
    owned.push(m.geometry);
  }
  stool.add(seat, leg);
  stool.visible = false;
  scene.add(stool);

  const benchMesh = new THREE.Mesh(new THREE.BoxGeometry(0.75, 0.5, 2.0), prop);
  benchMesh.position.y = 0.25;
  benchMesh.castShadow = true;
  benchMesh.receiveShadow = true;
  owned.push(benchMesh.geometry);
  const bench = new THREE.Group();
  bench.add(benchMesh);
  bench.visible = false;
  scene.add(bench);

  return {
    scene,
    stand,
    stool,
    bench,
    dispose() {
      for (const item of owned) item.dispose();
      scene.clear();
    },
  };
}
