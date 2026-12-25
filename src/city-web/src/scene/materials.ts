import * as THREE from 'three';

/** Bütün bina malzemelerinin ortak değerleri. */
export const shared = {
  uNight: { value: 0 }, uTime: { value: 0 }, uSnow: { value: 0 }, uEmissive: { value: 1 }, uSaturation: { value: 1 },
};

const VERT_HEAD = /* glsl */ `
#include <common>
attribute vec4 aInfo; // tohum, ışık, yıpranma, soluklaşma
varying vec4 vInfo; varying vec3 vBox; varying vec3 vSize; varying vec3 vFace;
#ifdef DETAIL
attribute vec3 offset;
#endif
`;
const VERT_BODY = /* glsl */ `
vec3 transformed = vec3(position);
vInfo = aInfo; vFace = normal;
vSize = vec3(length(instanceMatrix[0].xyz), length(instanceMatrix[1].xyz), length(instanceMatrix[2].xyz));
#ifdef DETAIL
float scaleUnit = min(vSize.x, vSize.z);
transformed += offset * scaleUnit / max(vSize, vec3(1e-4));
#endif
vBox = transformed * vSize;
`;

function patch(m: THREE.Material, detail: boolean, fragment?: (s: string) => string): void {
  if (detail) m.defines = { ...m.defines, DETAIL: '' };
  m.onBeforeCompile = (s) => {
    Object.assign(s.uniforms, shared);
    s.vertexShader = s.vertexShader.replace('#include <common>', VERT_HEAD).replace('#include <begin_vertex>', VERT_BODY);
    if (fragment) s.fragmentShader = fragment(s.fragmentShader);
  };
  m.customProgramCacheKey = () => `byt-${detail}-${fragment ? 1 : 0}`;
}

const FRAG_HEAD = /* glsl */ `
#include <common>
varying vec4 vInfo; varying vec3 vBox; varying vec3 vSize; varying vec3 vFace;
uniform float uNight, uTime, uSnow, uEmissive, uSaturation;
float hash(vec3 p) { p = fract(p * 0.3183099 + vInfo.x); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
vec3 vGlow = vec3(0.0);
`;
const FRAG_COLOR = /* glsl */ `
#include <color_fragment>
{
  float grey = dot(diffuseColor.rgb, vec3(0.3, 0.6, 0.1));
  diffuseColor.rgb = mix(vec3(grey), diffuseColor.rgb, uSaturation);
#ifndef DETAIL
  if (abs(vFace.y) < 0.5) {
    float along = abs(vFace.x) > 0.5 ? vBox.z : vBox.x;
    float width = abs(vFace.x) > 0.5 ? vSize.z : vSize.x;
    float cols = max(1.0, floor(width / 0.62)), rows = max(1.0, floor(vSize.y / 0.72));
    vec2 uv = vec2((along / width + 0.5) * cols, vBox.y / vSize.y * rows);
    vec2 cell = floor(uv), f = fract(uv);
    vec2 px = fwidth(uv);
    float sharp = 1.0 - smoothstep(0.35, 1.0, max(px.x, px.y));
    vec2 e = smoothstep(vec2(0.2) - px, vec2(0.2) + px, f) * (1.0 - smoothstep(vec2(0.8) - px, vec2(0.8) + px, f));
    float win = mix(0.36, e.x * e.y, sharp);
    float h = hash(vec3(cell, dot(vFace, vec3(1.0, 2.0, 3.0))));
    float broken = step(1.0 - vInfo.z * 0.55, h);
    vec3 glass = mix(diffuseColor.rgb * 0.42 + vec3(0.02, 0.05, 0.08), vec3(0.05), broken);
    float lit = step(1.0 - vInfo.y, fract(h * 7.13)) * (1.0 - broken);
    vec3 lamp = mix(vec3(1.0, 0.72, 0.34), vec3(1.0, 0.9, 0.68), fract(h * 3.7));
    diffuseColor.rgb = mix(diffuseColor.rgb, glass, win * 0.8);
    vGlow = lamp * win * mix(vInfo.y, lit, sharp) * uNight * uEmissive;
    // Dibe doğru koyulaşma: ucuz bir ortam kapatması.
    diffuseColor.rgb *= mix(0.68, 1.0, smoothstep(0.0, 1.6, vBox.y));
  } else if (vFace.y > 0.5) {
    diffuseColor.rgb = mix(diffuseColor.rgb * 1.06, vec3(0.95, 0.97, 1.0), uSnow);
    vec2 edge = vSize.xz * 0.5 - abs(vBox.xz);
    diffuseColor.rgb *= mix(0.86, 1.0, smoothstep(0.02, 0.1, min(edge.x, edge.y)));
  }
#else
  if (vFace.y > 0.6) diffuseColor.rgb = mix(diffuseColor.rgb, vec3(0.95, 0.97, 1.0), uSnow * 0.8);
#endif
  float worn = hash(floor(vBox * 2.2));
  diffuseColor.rgb = mix(diffuseColor.rgb, mix(vec3(0.42, 0.4, 0.36), vec3(0.3, 0.38, 0.24), step(vBox.y, 1.2 + worn)), vInfo.z * 0.5);
  float dim = clamp(vInfo.w, 0.0, 1.0), hot = clamp(-vInfo.w, 0.0, 1.0);
  float g2 = dot(diffuseColor.rgb, vec3(0.3, 0.6, 0.1));
  diffuseColor.rgb = mix(diffuseColor.rgb, vec3(g2 * 0.35 + 0.42), dim * 0.88);
  vGlow *= 1.0 - dim;
  vGlow += diffuseColor.rgb * hot * (0.55 + 0.25 * sin(uTime * 3.0));
}
`;

export function buildingMaterial(detail: boolean, roughness: number): THREE.MeshStandardMaterial {
  const m = new THREE.MeshStandardMaterial({ roughness, metalness: 0, vertexColors: detail });
  patch(m, detail, (s) => s.replace('#include <common>', FRAG_HEAD).replace('#include <color_fragment>', FRAG_COLOR)
    .replace('#include <emissivemap_fragment>', '#include <emissivemap_fragment>\n totalEmissiveRadiance += vGlow;'));
  return m;
}

export function depthMaterial(detail: boolean): THREE.MeshDepthMaterial {
  const m = new THREE.MeshDepthMaterial({ depthPacking: THREE.RGBADepthPacking });
  patch(m, detail);
  return m;
}
