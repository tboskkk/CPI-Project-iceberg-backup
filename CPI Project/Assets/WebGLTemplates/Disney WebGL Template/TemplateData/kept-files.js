// What the browser keeps of the game between visits. Unity's loader stores files itself ("UnityCache"), but by default it
// asks the server about each one at every start, and many servers answer that by sending the whole file again.
var keptFiles = (function () {
  // Unity's names for its storage, from the loader.
  var DATABASE = "UnityCache", TABLE = "RequestMetaDataStore";
  var HASHED = /(^|_)[0-9a-f]{32}(?=\.)/;

  function fileName(url) {
    return url.split(/[?#]/)[0].split("/").pop();
  }

  // For Unity's cacheControl. A file with a hash in its name never changes: once stored, the server isn't asked again.
  // The list of packs keeps its name in an update, so that one is always asked for.
  function control(url) {
    if (HASHED.test(fileName(url))) return "immutable";
    return /\/StreamingAssets\/aa\//.test(url) ? "must-revalidate" : "no-store";
  }

  // The stored files to remove: program files this page doesn't use, and all but the newest version of each pack.
  // entries: [{url, updatedAt}], current: the addresses of this page's program files.
  function outdated(entries, current) {
    var folders = current.map(function (url) { return url.slice(0, url.lastIndexOf("/") + 1); });
    var newest = {};
    function pack(entry) {
      var name = fileName(entry.url);
      return /\.bundle$/.test(name) && HASHED.test(name) ? name.replace(HASHED, "") : null;
    }
    entries.forEach(function (entry) {
      var name = pack(entry);
      if (name && !(newest[name] && newest[name].updatedAt >= entry.updatedAt)) newest[name] = entry;
    });
    return entries.filter(function (entry) {
      var name = pack(entry);
      if (name) return newest[name] !== entry;
      return folders.indexOf(entry.url.slice(0, entry.url.lastIndexOf("/") + 1)) >= 0 && current.indexOf(entry.url) < 0;
    });
  }

  function openDatabase() {
    return new Promise(function (done, failed) {
      var request = indexedDB.open(DATABASE);
      // There is none yet: leave making it to Unity.
      request.onupgradeneeded = function () { request.transaction.abort(); };
      request.onsuccess = function () { done(request.result); };
      request.onerror = function (event) { event.preventDefault(); failed(request.error); };
    });
  }

  function finished(transaction) {
    return new Promise(function (done, failed) {
      transaction.oncomplete = done;
      transaction.onerror = transaction.onabort = function () { failed(transaction.error); };
    });
  }

  // Removes what an update left behind. Unity also empties the storage when the game has a new version number, but a file
  // with a hash in its name is as good as before: it gets the new number. Over 1 GB Unity removes what was stored first, even when it is in use: this page's
  // program files are marked as just used, so they go last.
  async function tidy(config) {
    var current = [config.dataUrl, config.frameworkUrl, config.codeUrl].filter(Boolean).map(function (url) { return new URL(url, document.URL).href; });
    var database = await openDatabase();
    try {
      if (!database.objectStoreNames.contains(TABLE)) return;
      var entries = await new Promise(function (done, failed) {
        var request = database.transaction([TABLE], "readonly").objectStore(TABLE).getAll();
        request.onsuccess = function () { done(request.result); };
        request.onerror = function () { failed(request.error); };
      });
      var old = outdated(entries, current);
      var cache = await caches.open(DATABASE + "_" + config.companyName + "_" + config.productName);
      for (var i = 0; i < old.length; i++) await cache.delete(old[i].url);
      var change = database.transaction([TABLE], "readwrite"), table = change.objectStore(TABLE);
      old.forEach(function (entry) { table.delete(entry.url); });
      entries.forEach(function (entry) {
        if (old.indexOf(entry) >= 0 || !HASHED.test(fileName(entry.url))) return;
        entry.version = config.productVersion;
        if (current.indexOf(entry.url) >= 0) entry.accessedAt = Date.now();
        table.put(entry);
      });
      await finished(change);
      if (old.length) console.log("Removed " + old.length + " outdated game files from the browser");
    } finally {
      database.close();
    }
  }

  // The page itself has no hash in its name, and a browser may show a kept copy after an update. True: the server has a page
  // with other program files, and this one is being loaded again. Only once per version, so it can't go round in circles.
  // Nor when isLate says so: the game is already starting then.
  async function newPage(config, isLate) {
    var names = [config.dataUrl, config.frameworkUrl, config.codeUrl].filter(Boolean).map(fileName);
    var response = await fetch(document.URL.split("#")[0], { cache: "no-cache" });
    var page = response.ok ? await response.text() : "";
    if (page.indexOf("createUnityInstance") < 0 || names.every(function (name) { return page.indexOf(name) >= 0; })) return false;
    if (isLate()) return false;
    if (sessionStorage.getItem("icebergReloadedFrom") === names[0]) return false;
    sessionStorage.setItem("icebergReloadedFrom", names[0]);
    location.reload();
    return true;
  }

  // The game must start whatever happens here: a browser without storage, no connection, a slow answer.
  function atMost(seconds, start, otherwise) {
    var late = false;
    return Promise.race([
      start(function () { return late; }).catch(function (error) { console.log("Kept game files: " + error); return otherwise; }),
      new Promise(function (done) { setTimeout(function () { late = true; done(otherwise); }, seconds * 1000); })
    ]);
  }

  // Unity gives a downloaded file to the game before it has finished storing it. The game downloads a pack and then asks for
  // it again to use it: the loader didn't find it yet and downloaded it a second time. So looking for a file waits while
  // that same file is being stored. If storing fails or takes too long, the loader asks the server, as it did before.
  function waitForStoring(seconds) {
    if (!window.Cache) return;
    var put = Cache.prototype.put, match = Cache.prototype.match, storing = new Map();
    function address(request) {
      return new URL(request.url || request, document.URL).href;
    }
    Cache.prototype.put = function (request) {
      var result = put.apply(this, arguments), key = address(request);
      function done() { if (storing.get(key) === ended) storing.delete(key); }
      var ended = result.then(done, done);
      storing.set(key, ended);
      return result;
    };
    Cache.prototype.match = function (request) {
      var cache = this, args = arguments, ended = storing.get(address(request));
      if (!ended) return match.apply(cache, args);
      return Promise.race([ended, new Promise(function (late) { setTimeout(late, seconds * 1000); })]).then(function () { return match.apply(cache, args); });
    };
  }

  // Calls start when the game can be loaded.
  async function prepare(config, start) {
    try { waitForStoring(5); } catch (error) { console.log("Kept game files: " + error); }
    if (await atMost(5, function (isLate) { return newPage(config, isLate); }, false)) return;
    await atMost(5, function () { return tidy(config); });
    start();
  }

  return { control: control, outdated: outdated, waitForStoring: waitForStoring, prepare: prepare };
})();
