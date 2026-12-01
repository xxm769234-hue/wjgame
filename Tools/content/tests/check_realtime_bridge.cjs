const fs = require('fs'), vm = require('vm'), assert = require('assert');
const source = fs.readFileSync('Assets/_Imported/weijun-game-project/Assets/Plugins/WeChatPlatformBridge.jslib', 'utf8');
let count = 0;
function fixture() {
  const tasks = [], messages = [], options = [];
  const context = { UTF8ToString: value => value, LibraryManager: { library: {} }, mergeInto: Object.assign,
    WJRealtimeState: { socket: null, receiverName:'', generation:0 }, WJRealtimeNotify: (...args) => messages.push(args),
    wx: { connectSocket: value => {
      options.push(value); const callbacks = {}, closes = [];
      const task = { callbacks, closes, onOpen: callback => callbacks.open = callback, onMessage: callback => callbacks.message = callback,
        onClose: callback => callbacks.close = callback, onError: callback => callbacks.error = callback,
        close: value => { closes.push(value); if (value.fail) value.fail({errMsg:'task not found'}); } };
      tasks.push(task); return task;
    } }
  };
  vm.runInNewContext(source, context);
  return { context, tasks, messages, options, api: context.LibraryManager.library };
}
function check(label, action) { action(fixture()); console.log('PASS ' + label); count++; }
check('handshake includes authorization, channel and actual client version', ({api,options}) => {
  api.WJ_RealtimeConnect('home','wss://test','Bearer test','DEFAULT','10001');
  assert.equal(options[0].header.Authorization,'Bearer test'); assert.equal(options[0].header['X-Client-Channel'],'DEFAULT');
  assert.equal(options[0].header['X-Client-Version-Code'],'10001');
});
check('server-closed task is not closed again on reconnect', ({api,tasks}) => {
  api.WJ_RealtimeConnect('home','wss://test','token','DEFAULT','10001'); tasks[0].callbacks.close({reason:'denied'});
  api.WJ_RealtimeConnect('home','wss://test','token','DEFAULT','10001'); assert.equal(tasks[0].closes.length,0);
});
check('late previous close cannot clear current socket or notify new session', ({api,tasks,context,messages}) => {
  api.WJ_RealtimeConnect('home','wss://test','token','DEFAULT','10001');
  api.WJ_RealtimeConnect('home','wss://test','token','DEFAULT','10001');
  tasks[0].callbacks.close({reason:'late'}); assert.strictEqual(context.WJRealtimeState.socket,tasks[1]); assert.equal(messages.length,0);
  assert.equal(typeof tasks[0].closes[0].fail,'function');
});
check('explicit close consumes SDK task-not-found error and ignores late event', ({api,tasks,context,messages}) => {
  api.WJ_RealtimeConnect('home','wss://test','token','DEFAULT','10001'); api.WJ_RealtimeClose();
  tasks[0].callbacks.close({reason:'late'}); assert.equal(context.WJRealtimeState.socket,null); assert.equal(messages.length,0);
  assert.equal(typeof tasks[0].closes[0].fail,'function');
});
check('synchronous connect failure is delivered', ({api,context,messages}) => {
  context.wx.connectSocket = () => {throw Error('connect failed');};
  api.WJ_RealtimeConnect('home','wss://test','token','DEFAULT','10001'); assert.equal(messages[0][0],'OnRealtimeError');
});
check('missing task produces a recoverable error', ({api,context,messages}) => {
  context.wx.connectSocket = () => null; api.WJ_RealtimeConnect('home','wss://test','token','DEFAULT','10001');
  assert.equal(messages[0][0],'OnRealtimeError');
});
console.log('Realtime bridge checks passed: ' + count);
