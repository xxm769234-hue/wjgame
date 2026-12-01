const fs = require('fs'), vm = require('vm'), assert = require('assert');
const source = fs.readFileSync('Assets/_Imported/weijun-game-project/Assets/Plugins/WeChatPlatformBridge.jslib', 'utf8');
let count = 0;
function run(label, wx, expected) {
  const heap = new Float32Array(8);
  const context = { LibraryManager: { library: {} }, mergeInto: Object.assign, HEAPF32: heap, wx };
  vm.runInNewContext(source, context);
  const result = context.LibraryManager.library.WJ_GetHomeSafeArea(4);
  assert.equal(result, expected ? 1 : 0);
  if (expected) expected.forEach((value, i) => assert.ok(Math.abs(heap[i + 1] - value) < 1e-6, label));
  assert.equal(heap[0], 0); assert.equal(heap[5], 0);
  console.log('PASS ' + label); count++;
}
run('standard landscape', { getWindowInfo: () => ({ windowWidth: 1920, windowHeight: 1080 }) }, [0,0,1,1]);
run('notch and home indicator converted to bottom-left coordinates', {
  getWindowInfo: () => ({ windowWidth: 844, windowHeight: 390, safeArea: { left:44, right:800, top:0, bottom:369 } })
}, [44/844,21/390,756/844,369/390]);
run('capsule does not shrink the entire viewport', {
  getWindowInfo: () => ({ windowWidth: 844, windowHeight: 390, safeArea: { left:44, right:800, top:0, bottom:369 } }),
  getMenuButtonBoundingClientRect: () => ({ left:707, right:794, top:4, bottom:36, width:87 })
}, [44/844,21/390,756/844,369/390]);
run('legacy system info fallback', { getSystemInfoSync: () => ({ windowWidth:800, windowHeight:450 }) }, [0,0,1,1]);
run('unavailable capsule keeps usable viewport', { getWindowInfo: () => ({ windowWidth:800, windowHeight:450 }), getMenuButtonBoundingClientRect: () => {throw Error();} }, [0,0,1,1]);
run('zero capsule ignored', { getWindowInfo: () => ({ windowWidth:800, windowHeight:450 }), getMenuButtonBoundingClientRect: () => ({ width:0,top:0,bottom:0 }) }, [0,0,1,1]);
run('out-of-window safe area clipped', { getWindowInfo: () => ({ windowWidth:800, windowHeight:450, safeArea: {left:-10,top:-5,right:900,bottom:500} }) }, [0,0,1,1]);
run('missing wx falls back to Unity', undefined, null);
run('failed platform call falls back to Unity', { getWindowInfo: () => {throw Error();} }, null);
run('invalid dimensions rejected', { getWindowInfo: () => ({windowWidth:0,windowHeight:390}) }, null);
run('non-finite dimensions rejected', { getWindowInfo: () => ({windowWidth:Infinity,windowHeight:390}) }, null);
console.log('Home safe area checks passed: ' + count);
const capsuleContext = {
  LibraryManager: { library: {} }, mergeInto: Object.assign, HEAPF32: new Float32Array(4),
  wx: {
    getWindowInfo: () => ({ windowWidth: 844, windowHeight: 390 }),
    getMenuButtonBoundingClientRect: () => ({ left:707, right:794, top:4, bottom:36, width:87 })
  }
};
vm.runInNewContext(source, capsuleContext);
assert.equal(capsuleContext.LibraryManager.library.WJ_GetHomeCapsule(0), 1);
[699/844,346/390,103/844,44/390].forEach((value, index) =>
  assert.ok(Math.abs(capsuleContext.HEAPF32[index] - value) < 1e-6));
capsuleContext.wx.getMenuButtonBoundingClientRect = () => ({width:0});
assert.equal(capsuleContext.LibraryManager.library.WJ_GetHomeCapsule(0), 0);
console.log('PASS capsule avoidance uses a separate rectangle with touch margin');
