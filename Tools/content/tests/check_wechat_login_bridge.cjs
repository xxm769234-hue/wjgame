const fs = require('fs');
const vm = require('vm');
const assert = require('assert');
const source = fs.readFileSync('Assets/_Imported/weijun-game-project/Assets/Plugins/WeChatPlatformBridge.jslib', 'utf8');
let count = 0;
function run(label, setup, verify) {
  const messages = [], timers = new Map();
  let timerId = 0, options;
  const context = {
    LibraryManager: { library: {} }, mergeInto: Object.assign, UTF8ToString: x => x,
    SendMessage: (...args) => messages.push(args),
    setTimeout: (fn, delay) => { assert.equal(delay, 15000); timers.set(++timerId, fn); return timerId; },
    clearTimeout: id => timers.delete(id),
    wx: { login: value => { options = value; } }
  };
  setup(context);
  vm.runInNewContext(source, context);
  context.LibraryManager.library.WJ_WeChatLogin('GameBoot');
  verify({ messages, timers, options, context });
  count++; console.log('PASS ' + label);
}
run('success delivered once and timer cleared', () => {}, ({ options, messages, timers }) => {
  assert.equal(options.timeout, 15000);
  options.success({ code: 'code' }); options.success({ code: 'duplicate' }); options.fail({ errMsg: 'late' });
  assert.deepEqual(messages, [['GameBoot', 'OnWeChatLoginCodeReceived', 'code']]); assert.equal(timers.size, 0);
});
run('missing callback times out and late result is ignored', () => {}, ({ options, messages, timers }) => {
  [...timers.values()][0](); options.success({ code: 'late' });
  assert.equal(messages.length, 1); assert.equal(messages[0][1], 'OnWeChatLoginFailed'); assert.match(messages[0][2], /超时/);
});
run('empty code fails', () => {}, ({ options, messages }) => {
  options.success({}); assert.equal(messages[0][1], 'OnWeChatLoginFailed');
});
run('platform failure delivered once', () => {}, ({ options, messages, timers }) => {
  options.fail({ errMsg: 'network' }); options.success({ code: 'late' });
  assert.deepEqual(messages, [['GameBoot', 'OnWeChatLoginFailed', 'network']]); assert.equal(timers.size, 0);
});
run('synchronous platform error releases timer', c => { c.wx.login = () => { throw Error('platform'); }; }, ({ messages, timers }) => {
  assert.equal(messages[0][1], 'OnWeChatLoginFailed'); assert.equal(timers.size, 0);
});
run('unsupported environment reports failure', c => { delete c.wx; }, ({ messages, timers }) => {
  assert.equal(messages[0][1], 'OnWeChatLoginFailed'); assert.equal(timers.size, 0);
});
run('GameGlobal fallback delivers callback', c => {
  c.GameGlobal = { Module: { SendMessage: c.SendMessage } }; delete c.SendMessage;
}, ({ options, messages }) => { options.success({ code: 'code' }); assert.equal(messages[0][1], 'OnWeChatLoginCodeReceived'); });
run('late old attempt cannot complete a new attempt', () => {}, ({ context, options, messages, timers }) => {
  const old = options; [...timers.values()][0]();
  let fresh; context.wx.login = value => { fresh = value; };
  context.LibraryManager.library.WJ_WeChatLogin('GameBoot'); old.success({ code: 'old' }); fresh.success({ code: 'new' });
  assert.equal(messages.length, 2); assert.equal(messages[1][2], 'new');
});
console.log('WeChat bridge checks passed: ' + count);
