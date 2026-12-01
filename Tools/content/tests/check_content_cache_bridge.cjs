const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const source = fs.readFileSync(path.join(__dirname, '../../../Assets/_Project/Plugins/WebGL/BookDreamContent.jslib'), 'utf8');
const context = {
  LibraryManager: { library: {} },
  mergeInto: Object.assign,
  UTF8ToString: value => value,
};
vm.createContext(context);
vm.runInContext(source, context);
const status = context.LibraryManager.library.BookDream_ContentCacheStatus;
assert.equal(status('https://assets.test/sample.bundle'), -1);
context.GameGlobal = {};
assert.equal(status('https://assets.test/sample.bundle'), -1);
let received;
context.GameGlobal.manager = { getCachePath(url) { received = url; return 'wxfile://cached/sample.bundle'; } };
assert.equal(status('https://assets.test/sample.bundle'), 1);
assert.equal(received, 'https://assets.test/sample.bundle');
context.GameGlobal.manager.getCachePath = () => '';
assert.equal(status('https://assets.test/sample.bundle'), 0);
context.GameGlobal.manager.getCachePath = () => { throw new Error('cache unavailable'); };
assert.equal(status('https://assets.test/sample.bundle'), -1);
console.log('PASS cache bridge: SDK hit/miss, exact URL, absent SDK and probe failure');

if (process.argv[2]) {
  const directory = process.argv[2];
  const namespace = fs.readFileSync(path.join(directory, 'unity-namespace.js'), 'utf8');
  const declaration = namespace.slice(namespace.indexOf('const unityNamespace ='), namespace.indexOf('\n};') + 3);
  const check = `${declaration}\nunityNamespace.maxStorage;`;
  const game = { canvas: { width: 1920, height: 1080 } };
  assert.equal(vm.runInNewContext(check, { GameGlobal: game }), 200);
  game.BOOKDREAM_CACHE_STORAGE_MB = 1024;
  assert.equal(vm.runInNewContext(check, { GameGlobal: game }), 1024);
  game.BOOKDREAM_CACHE_STORAGE_MB = '1024';
  assert.equal(vm.runInNewContext(check, { GameGlobal: game }), 200);
  game.BOOKDREAM_CACHE_STORAGE_MB = 0;
  assert.equal(vm.runInNewContext(check, { GameGlobal: game }), 200);
  const config = fs.readFileSync(path.join(directory, 'content-config.js'), 'utf8');
  vm.runInNewContext(config, { GameGlobal: game });
  assert.equal(game.BOOKDREAM_CACHE_STORAGE_MB, 200);
  const predicate = namespace.match(/unityNamespace\.isCacheableFile = function \(path\) \{[\s\S]*?\n\};/)[0];
  const scope = { unityNamespace: {} };
  vm.runInNewContext(predicate, scope);
  assert.equal(scope.unityNamespace.isCacheableFile('https://assets.test/home_abc.bundle'), true);
  assert.equal(scope.unityNamespace.isCacheableFile('https://assets.test/catalog.json'), false);
  console.log('PASS exported cache configuration: safe default, approved-quota override, invalid values, bundle eligibility');
}
