import * as THREE from 'three';
import type { City, District } from '../packet';
import type { CityScene } from './city';
import type { CityTheme } from './themes';

const D = new THREE.Object3D();
interface Car { d: District; at: number; speed: number; lane: number }

/** Süs katmanı: gökyüzü, yıldızlar, arabalar, yayalar, kar ve yağmur. Dosya bilgisi taşımaz. */
export class Ambience {
  snow = 0; private readonly paint = new THREE.MeshLambertMaterial();
  private readonly dome: THREE.Mesh<THREE.SphereGeometry, THREE.ShaderMaterial>;
  private cars?: THREE.InstancedMesh; private walkers?: THREE.InstancedMesh; private routes: Car[] = []; private steps: Car[] = [];
  private fall?: THREE.Points; private kind = ''; private top = (_: number) => 0; private side = 100;

  constructor(private readonly scene: THREE.Scene) {
    this.dome = new THREE.Mesh(new THREE.SphereGeometry(1, 24, 16), new THREE.ShaderMaterial({
      side: THREE.BackSide, depthWrite: false, depthTest: false, fog: false, toneMapped: false,
      uniforms: { a: { value: new THREE.Color() }, b: { value: new THREE.Color() }, n: { value: 0 } },
      vertexShader: 'varying vec3 p; void main(){ p=position; vec4 q=projectionMatrix*vec4(mat3(modelViewMatrix)*position,1.0); gl_Position=q.xyww; }',
      fragmentShader: `varying vec3 p; uniform vec3 a,b; uniform float n;
        float h(vec3 q){ q=fract(q*0.1031); q+=dot(q,q.zyx+31.32); return fract((q.x+q.y)*q.z); }
        void main(){ vec3 d=normalize(p); vec3 c=mix(b,a,smoothstep(-0.05,0.65,d.y));
        float s=step(0.9975,h(floor(d*190.0)))*n*smoothstep(0.02,0.3,d.y); gl_FragColor=vec4(c+s*0.8,1.0); #include <colorspace_fragment>
        }`,
    }));
    this.dome.material.fragmentShader = this.dome.material.fragmentShader.replace('1.0); #include', '1.0);\n#include');
    this.dome.renderOrder = -10; this.dome.frustumCulled = false;
    scene.add(this.dome);
  }

  sky(top: THREE.Color, low: THREE.Color, night: number) {
    const u = this.dome.material.uniforms;
    u['a']!.value.copy(top); u['b']!.value.copy(low); u['n']!.value = night;
  }

  /** Mevsimi tarihten, havayı günün tohumundan seçer. Aynı gün hep aynı hava olur. */
  static weather(date: Date): 'snow' | 'rain' | 'leaves' | 'clear' {
    const m = date.getMonth(), s = Math.sin((date.getFullYear() * 372 + m * 31 + date.getDate()) * 12.9898) * 43758.5453, r = s - Math.floor(s);
    if (m === 11 || m < 2) return r < 0.55 ? 'snow' : r < 0.7 ? 'rain' : 'clear';
    if (m >= 8 && m <= 10) return r < 0.4 ? 'leaves' : r < 0.6 ? 'rain' : 'clear';
    return r < 0.18 ? 'rain' : 'clear';
  }

  build(city: City, _theme: CityTheme, top: (depth: number) => number) {
    this.top = top; this.side = city.side;
    for (const m of [this.cars, this.walkers]) if (m) { this.scene.remove(m); m.geometry.dispose(); m.dispose(); }
    const wide = city.districts.filter((d) => Math.min(d.w, d.d) > 6).sort((a, b) => b.w * b.d - a.w * a.d).slice(0, 60);
    const route = (n: number, speed: number, lane: number): Car[] => wide.length === 0 ? [] : Array.from({ length: n }, (_, i) => ({ d: wide[i % wide.length]!, at: (i * 0.618) % 1, speed: speed * (0.7 + ((i * 37) % 10) / 16) * (i % 2 ? 1 : -1), lane }));
    this.routes = route(Math.min(220, wide.length * 6), 6, 0.3); this.steps = route(Math.min(260, wide.length * 7), 0.9, 0.75);
    const make = (g: THREE.BufferGeometry, n: number, colors: string[]) => {
      const m = new THREE.InstancedMesh(g, this.paint, Math.max(1, n));
      m.count = n; m.frustumCulled = false;
      for (let i = 0; i < n; i++) m.setColorAt(i, new THREE.Color(colors[i % colors.length]!));
      this.scene.add(m); return m;
    };
    this.cars = make(new THREE.BoxGeometry(0.22, 0.17, 0.46).translate(0, 0.1, 0), this.routes.length, ['#c8553d', '#f4efe2', '#5b8aa6', '#e8a33d', '#2d3338']);
    this.walkers = make(new THREE.CapsuleGeometry(0.035, 0.09, 2, 6).translate(0, 0.08, 0), this.steps.length, ['#8a5a83', '#3c8288', '#d08a3c', '#f4efe2']);
  }

  private place(m: THREE.InstancedMesh, list: Car[], dt: number) {
    list.forEach((c, i) => {
      const { d } = c, inset = Math.min(0.5, Math.min(d.w, d.d) * 0.02) * c.lane, w = d.w - inset * 2, h = d.d - inset * 2, len = 2 * (w + h);
      c.at = (((c.at + (c.speed * dt) / len) % 1) + 1) % 1;
      let p = c.at * len, x = d.x + inset, z = d.z + inset, turn = 0;
      if (p < w) { x += p; turn = Math.PI / 2; } else if ((p -= w) < h) { x += w; z += p; } else if ((p -= h) < w) { x += w - p; z += h; turn = Math.PI / 2; } else { z += h - (p - w); }
      D.position.set(x, this.top(d.depth), z); D.rotation.y = turn; D.updateMatrix(); m.setMatrixAt(i, D.matrix);
    });
    m.instanceMatrix.needsUpdate = true;
  }

  private setFall(kind: string) {
    if (kind === this.kind) return;
    this.kind = kind;
    if (this.fall) { this.scene.remove(this.fall); this.fall.geometry.dispose(); this.fall = undefined; }
    this.snow = kind === 'snow' ? 0.55 : 0;
    if (kind === 'clear') return;
    const n = kind === 'leaves' ? 260 : 1800, p = new Float32Array(n * 3);
    for (let i = 0; i < p.length; i++) p[i] = Math.random() - 0.5;
    const g = new THREE.BufferGeometry(); g.setAttribute('position', new THREE.BufferAttribute(p, 3));
    this.fall = new THREE.Points(g, new THREE.PointsMaterial({ color: kind === 'snow' ? '#ffffff' : kind === 'rain' ? '#a9c3d6' : '#c9743a', size: kind === 'leaves' ? 3.2 : 2.2, sizeAttenuation: false, transparent: true, opacity: kind === 'rain' ? 0.5 : 0.85, depthWrite: false }));
    this.fall.frustumCulled = false; this.scene.add(this.fall);
  }

  update(dt: number, s: CityScene): boolean {
    const { traffic, weather } = s.settings;
    const near = s.cam.walking || s.cam.distance < 160;
    if (this.cars && this.walkers) {
      this.cars.visible = traffic && near; this.walkers.visible = traffic && near && s.cam.distance < 70;
      if (this.cars.visible) this.place(this.cars, this.routes, dt);
      if (this.walkers.visible) this.place(this.walkers, this.steps, dt);
    }
    const before = this.snow; this.setFall(weather && s.settings.theme !== 'space' && s.settings.theme !== 'desert' ? Ambience.weather(new Date()) : 'clear');
    if (before !== this.snow) s.light();
    if (this.fall) {
      const p = this.fall.geometry.getAttribute('position') as THREE.BufferAttribute, v = this.kind === 'rain' ? 1.4 : 0.09;
      for (let i = 0; i < p.count; i++) { let y = p.getY(i) - v * dt * (0.7 + (i % 7) * 0.08); if (y < -0.5) y += 1; p.setY(i, y); if (this.kind !== 'rain') p.setX(i, p.getX(i) + Math.sin(y * 20 + i) * dt * 0.01); }
      p.needsUpdate = true;
      const size = s.cam.walking ? 40 : Math.max(30, Math.min(this.side, s.cam.distance) * 1.4);
      this.fall.scale.set(size, size, size); this.fall.position.copy(s.cam.spot).setY(size * 0.45);
    }
    return !!this.cars?.visible || !!this.fall;
  }
}
