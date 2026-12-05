// The browser's WebSocket for NetClient. Messages wait in a queue until the
// game polls them once per frame, so nothing calls into C# from outside.
mergeInto(LibraryManager.library, {
  NetOpen: function (urlPtr) {
    var url = UTF8ToString(urlPtr);
    if (!url) url = (location.protocol === 'https:' ? 'wss://' : 'ws://') + location.host + '/ws';
    var net = window.__aalNet;
    if (net && net.ws) { try { net.ws.close(); } catch (e) {} }
    net = window.__aalNet = { q: [], state: 0, ws: null };
    try { net.ws = new WebSocket(url); } catch (e) { net.state = 3; return; }
    net.ws.onopen = function () { net.state = 1; };
    net.ws.onclose = function () { net.state = 3; };
    net.ws.onerror = function () { net.state = 3; };
    net.ws.onmessage = function (e) { if (typeof e.data === 'string') net.q.push(e.data); };
  },
  NetState: function () {
    var net = window.__aalNet;
    return net ? net.state : 3;
  },
  NetSend: function (ptr) {
    var net = window.__aalNet;
    if (net && net.ws && net.state === 1) net.ws.send(UTF8ToString(ptr));
  },
  NetClose: function () {
    var net = window.__aalNet;
    if (net && net.ws) { try { net.ws.close(); } catch (e) {} net.state = 3; }
  },
  NetPoll: function () {
    var net = window.__aalNet;
    if (!net || net.q.length === 0) return null;
    var s = net.q.shift();
    var n = lengthBytesUTF8(s) + 1;
    var buf = _malloc(n);
    stringToUTF8(s, buf, n);
    return buf;
  }
});
