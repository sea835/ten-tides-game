import { AgXToneMapping, NoToneMapping, SRGBColorSpace, type Camera, type PerspectiveCamera, type Scene } from "three";
import { RenderPipeline, type WebGPURenderer } from "three/webgpu";
import { Fn, clamp, convertToTexture, distance, dot, float, fwidth, int, mix, pass, perspectiveDepthToViewZ, smoothstep, uniform, renderOutput, sRGBTransferEOTF, sRGBTransferOETF, toneMapping, uv, vec2, vec3, vec4 } from "three/tsl";
import { ao } from "three/addons/tsl/display/GTAONode.js";
import type { TextureNode } from "three/webgpu";
import { bloom } from "three/addons/tsl/display/BloomNode.js";
import { smaa } from "three/addons/tsl/display/SMAANode.js";
import type { F, V2, V3, V4 } from "./gpu/slots.ts";
import { createGodRays } from "./GodRays.tsx";
import type { ViewLayer } from "./battle/ViewModel.tsx";
import { barrelFxScene } from "./battle/BarrelFx.tsx";
import type { PrepTarget } from "./shaderPrep.ts";
import { getGraphics, targetDpr } from "./graphics.ts";
import { gradeUniforms } from "./atmosphere.ts";

/** Tỉ lệ điểm ảnh từ mức này trở lên thì khỏi khử răng cưa SMAA. */
const SMAA_OFF_DPR = 1.75;

// Chuỗi hậu kỳ của cảnh, dựng bằng RenderPipeline của three (node TSL, chạy cả WebGPU lẫn WebGL 2):
//   cảnh (tuyến tính, HDR) → bóng tối ở khe, góc, chân cây (AO, chỉ mức Cao) → tia nắng xuyên cây, nhà (GodRays.tsx)
//   → Bloom (lửa, dung nham, nắng loá toả quầng) → ghép súng trước mặt (HDR) → phơi sáng → tone map kiểu phim AgX
//   (màu tự nhiên, không cháy sáng) → chỉnh màu (bão hoà thấp, ngả lạnh, tương phản nhẹ)
//   → góc màn hình tối nhẹ (trừ chỗ có súng)
//   → đổi sang sRGB → khử răng cưa SMAA (cần ảnh đã ở sRGB, nên đứng cuối).
// Không dùng tone map + sRGB tự động của pipeline (`outputColorTransform = false`): ta cần chấm màu SAU tone map và
// khử răng cưa SAU đổi màu, như chuỗi cũ.

export interface PostFx {
  /** Vẽ cả khung hình (cảnh, hậu kỳ, súng trước mặt) ra màn hình. */
  render: () => void;
  /** Các đích vẽ thật của chuỗi, để dịch sẵn shader đúng đích (shaderPrep.ts). */
  targets: PrepTarget[];
  dispose: () => void;
}

/** Bão hoà dưới 1: màu hơi trầm, không khí chiến trường u ám (AgX đã tự giữ màu, đẩy thêm thì cỏ, nước loè loẹt). */
const SATURATION = 0.9;
/** Tương phản nhẹ, giãn quanh 0.5 trên màu đã mã hoá sRGB. */
const CONTRAST = 0.06;
/** Ngả lạnh rất nhẹ (bớt đỏ, thêm lam): trời âm u thay vì nắng vàng rực. */
const TINT = vec3(0.97, 0.99, 1.02);
/** Góc tối: offset 0.3, darkness 0.5 (kiểu Vignette mặc định của postprocessing). */
const VIGNETTE_OFFSET = 0.3;
const VIGNETTE_DARKNESS = 0.5;

function grade(rgb: V3): V3 {
  // Độ sáng theo Rec.709 (mắt nhạy lục nhất): trung bình cộng ba kênh làm lá cây sáng bật lên khi đổi bão hoà.
  const luma = dot(rgb, vec3(0.2126, 0.7152, 0.0722));
  const saturated = mix(vec3(luma, luma, luma), rgb, SATURATION).mul(TINT) as V3;
  // Giãn tương phản trên màu ĐÃ mã hoá sRGB: giãn thẳng trên số tuyến tính thì vùng tối bị ép về âm, cảnh chiều tối ngả đỏ sẫm.
  const encoded = sRGBTransferOETF(saturated.max(0)) as V3;
  return sRGBTransferEOTF(encoded.sub(0.5).div(1 - CONTRAST).add(0.5).max(0)) as V3;
}

/** Hệ số góc tối: smoothstep(0.8, offset * 0.799, d * (darkness + offset)), cạnh ngược nên tự viết (smoothstep của GPU chỉ định nghĩa khi cạnh dưới < cạnh trên). */
function vignette(): F {
  const x = distance(uv(), vec2(0.5, 0.5)).mul(VIGNETTE_DARKNESS + VIGNETTE_OFFSET);
  const t = clamp(x.sub(0.8).div(VIGNETTE_OFFSET * 0.799 - 0.8), 0, 1);
  return t.mul(t).mul(t.mul(-2).add(3)) as F;
}

/**
 * Khử hạt AO: GTAO tính nửa độ phân giải với tia xoay ngẫu nhiên theo ô, để nguyên thì nền lấm tấm hạt đen. Trung bình 4×4
 * điểm ảnh AO quanh chỗ đang xét, điểm lệch độ sâu (mép vật) thì bỏ để bóng khe không lem ra ngoài. Không dùng
 * DenoiseNode của three: nó dựng lại pháp tuyến từ độ sâu ở từng mẫu, quá nặng khi vẽ 2x.
 */
function smoothAo(aoTex: TextureNode, depth: TextureNode, near: F, far: F): F {
  return Fn(() => {
    const at = uv();
    const zOf = (p: V2) => perspectiveDepthToViewZ(depth.sample(p).r, near, far).negate();
    const z = zOf(at).toVar();
    const texel = vec2(1, 1).div(vec2(aoTex.size(int(0)) as unknown as V2));
    // Mặt nhìn xiên (đất ở xa) độ sâu đổi nhanh theo điểm ảnh: nới ngưỡng theo độ dốc. Mẫu giữa luôn có trọng số nhỏ.
    const tol = z.mul(0.02).add(0.03).add(fwidth(z).mul(4)).toVar();
    const sum = aoTex.sample(at).r.mul(0.05).toVar();
    const weight = float(0.05).toVar();
    for (let y = 0; y < 4; y++) {
      for (let x = 0; x < 4; x++) {
        const p = at.add(vec2(x - 1.5, y - 1.5).mul(texel));
        const w = zOf(p).sub(z).abs().div(tol).oneMinus().max(0);
        sum.addAssign(aoTex.sample(p).r.mul(w));
        weight.addAssign(w);
      }
    }
    // Ở xa AO chỉ còn là nhiễu dưới một điểm ảnh, lại phủ lên cả sương mù: tắt dần.
    return mix(sum.div(weight), float(1), smoothstep(45, 130, z));
  })() as unknown as F;
}

/**
 * `full`: có AO (mức Cao); `view`: lớp súng trước mặt (chỉ trong trận). AO tính ở nửa độ phân giải, đọc độ sâu của
 * cảnh và tự dựng lại pháp tuyến từ độ sâu (khỏi vẽ thêm bản đồ pháp tuyến).
 */
export function createPostFx(renderer: WebGPURenderer, scene: Scene, camera: Camera, full: boolean, view: ViewLayer | null): PostFx {
  const scenePass = pass(scene, camera);
  const sceneColor = scenePass.getTextureNode();
  const sceneDepth = scenePass.getTextureNode("depth");
  // Khí nóng đầu nòng (BarrelFx) khúc xạ ảnh của lượt vẽ cảnh.
  barrelFxScene.texture = scenePass.getTexture("output");

  let color = sceneColor as unknown as V4;
  const uNear = uniform(0.1);
  const uFar = uniform(500);
  const aoPass = full ? ao(sceneDepth, null as never, camera) : null;
  if (aoPass) {
    // Tương đương N8AO cũ: bán kính 1.6, nửa độ phân giải, cường độ vừa phải (GTAO nâng độ che sáng lên luỹ thừa `scale`).
    aoPass.resolutionScale = 0.5;
    aoPass.radius.value = 1.6;
    aoPass.distanceFallOff.value = 1;
    aoPass.scale.value = 1.6;
    aoPass.samples.value = 12;
    const ao1 = smoothAo(aoPass.getTextureNode() as unknown as TextureNode, sceneDepth as unknown as TextureNode, uNear as unknown as F, uFar as unknown as F);
    // Alpha của ảnh cảnh: 1 ở vật đục, giảm theo độ dày khói (SmokeShell.tsx).
    color = vec4(color.rgb.mul(mix(float(1), ao1, color.a.clamp(0, 1))), color.a) as V4;
  }

  // Mức Cao lấy nhiều mẫu hơn cho tia mịn; Trung bình ít mẫu (tia hơi lấm tấm nhưng nhẹ).
  const rays = createGodRays(full ? 32 : 20);
  // Ra một ảnh: bloom và tone map cùng đọc, không thì khử hạt AO và tia nắng (vòng lặp nhiều mẫu) tính hai lần.
  color = convertToTexture(rays.apply(color, sceneColor, sceneDepth)) as unknown as V4;

  // Độ mạnh 0.25: BloomNode CỘNG cả năm tầng mờ (tổng trọng số 3), bản cũ trộn trung bình với độ mạnh 0.7.
  // Ngưỡng 1: chỉ chỗ sáng hơn trắng (lửa, dung nham, mặt trời loá) mới toả quầng.
  const glow = bloom(color, 0.25, 0.75, 1);
  glow.smoothWidth.value = 0.2;
  // Súng trước mặt ghép vào đây (HDR, trước phơi sáng) để chịu cùng phơi sáng đêm/ngày, tone map và chấm màu với cảnh.
  const lit = color.add(glow).rgb as V3;
  const hdr = view ? view.composite(lit) : lit;

  // Đêm: chỗ tối ngả xanh lạnh (mắt thấy trong đêm mất màu, nghiêng về xanh), nguồn sáng mạnh (lửa, đạn lửa) giữ màu.
  // Rồi nhân phơi sáng (mắt thích nghi với tối, DayCycle chỉnh dần). Cả hai là uniform: ngày thì cả hai về mức trung tính.
  const luma = dot(hdr, vec3(0.2126, 0.7152, 0.0722));
  const cool = vec3(luma.mul(0.82), luma.mul(1.0), luma.mul(1.42));
  const scotopic = gradeUniforms.uNightGrade.mul(0.6).mul(smoothstep(0.02, 0.7, luma).oneMinus());
  const exposed = mix(hdr, cool, scotopic).mul(gradeUniforms.uExposure) as V3;
  const mapped = toneMapping(AgXToneMapping, 1, exposed).rgb as V3;
  // Súng không bị góc tối đè (nó sát mắt, nằm ở góc dưới phải).
  const vig = view ? mix(vignette(), float(1), view.coverage) : vignette();
  const graded = grade(mapped).mul(vig);

  const encoded = renderOutput(vec4(graded, 1), NoToneMapping, SRGBColorSpace);
  // Vẽ từ 1,75x trở lên thì răng cưa nhỏ hơn một điểm ảnh màn hình: bỏ SMAA (5–12% GPU). Quyết một lần lúc dựng chuỗi,
  // theo độ phân giải đích của cài đặt (độ phân giải thích ứng hạ tạm thời không dựng lại chuỗi).
  const smaaPass = targetDpr(getGraphics()) >= SMAA_OFF_DPR ? null : smaa(encoded);
  const pipeline = new RenderPipeline(renderer, smaaPass ?? encoded);
  pipeline.outputColorTransform = false;

  const targets: PrepTarget[] = [{ target: scenePass.renderTarget }];
  if (view) targets.push({ target: view.target, camera: view.camera });

  return {
    render: () => {
      rays.update(camera);
      uNear.value = (camera as PerspectiveCamera).near;
      uFar.value = (camera as PerspectiveCamera).far;
      pipeline.render();
    },
    targets,
    dispose: () => {
      pipeline.dispose();
      smaaPass?.dispose();
      glow.dispose();
      aoPass?.dispose();
      scenePass.dispose();
      barrelFxScene.texture = null;
      view?.dispose();
    },
  };
}
