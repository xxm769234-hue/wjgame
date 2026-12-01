mergeInto(LibraryManager.library, {
  BookDream_ContentCacheStatus: function (urlPointer) {
    var game = typeof GameGlobal !== 'undefined' ? GameGlobal : null;
    if (!game || !game.manager || typeof game.manager.getCachePath !== 'function') return -1;
    try {
      return game.manager.getCachePath(UTF8ToString(urlPointer)) ? 1 : 0;
    } catch (error) {
      return -1;
    }
  },
  BookDream_ContentBaseUrl: function () {
    var root = typeof globalThis !== 'undefined' ? globalThis : typeof GameGlobal !== 'undefined' ? GameGlobal : {};
    var value = typeof root.BOOKDREAM_CONTENT_BASE_URL === 'string' ? root.BOOKDREAM_CONTENT_BASE_URL : '';
    var length = lengthBytesUTF8(value) + 1;
    var pointer = _malloc(length);
    stringToUTF8(value, pointer, length);
    return pointer;
  }
});
