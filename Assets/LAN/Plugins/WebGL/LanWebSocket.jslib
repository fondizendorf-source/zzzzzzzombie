mergeInto(LibraryManager.library, {
  LanWs_Connect: function (urlPtr) {
    var url = UTF8ToString(urlPtr);
    if (window.__lanWs) {
      try { window.__lanWs.close(); } catch (e) { }
    }
    window.__lanQueue = [];
    window.__lanState = 0; // 0 = connecting, 1 = open, 2 = closed/error
    try {
      var ws = new WebSocket(url);
      window.__lanWs = ws;
      // Обработчики старого сокета не должны менять состояние нового подключения.
      ws.onopen = function () {
        if (window.__lanWs !== ws) return;
        window.__lanState = 1;
        console.log('[LAN] ws open ' + url);
      };
      ws.onclose = function () {
        if (window.__lanWs !== ws) return;
        window.__lanState = 2;
        console.log('[LAN] ws closed');
      };
      ws.onerror = function () {
        if (window.__lanWs !== ws) return;
        window.__lanState = 2;
        console.log('[LAN] ws error');
      };
      ws.onmessage = function (ev) {
        if (window.__lanWs !== ws) return;
        if (typeof ev.data === 'string') window.__lanQueue.push(ev.data);
      };
    } catch (e) {
      window.__lanState = 2;
      console.log('[LAN] ws connect failed: ' + e);
    }
  },

  LanWs_State: function () {
    return window.__lanState || 0;
  },

  LanWs_Send: function (msgPtr) {
    if (window.__lanWs && window.__lanWs.readyState === 1) {
      try {
        window.__lanWs.send(UTF8ToString(msgPtr));
        return 1;
      } catch (e) {
        return 0;
      }
    }
    return 0;
  },

  // Возвращает указатель на UTF-8 строку (0, если очередь пуста).
  // IL2CPP копирует строку в C# и освобождает буфер.
  LanWs_Poll: function () {
    if (!window.__lanQueue || window.__lanQueue.length === 0) return 0;
    var s = window.__lanQueue.shift();
    var size = lengthBytesUTF8(s) + 1;
    var buffer = _malloc(size);
    stringToUTF8(s, buffer, size);
    return buffer;
  }
});
