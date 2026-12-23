mergeInto(LibraryManager.library, {
  // The page decides (see index.html in the WebGL template). A page without that falls back to Unity's own check.
  WebPhone_IsPhone: function () {
    if (typeof Module.icebergIsPhone === 'boolean') {
      return Module.icebergIsPhone ? 1 : 0;
    }
    return Module.SystemInfo && Module.SystemInfo.mobile ? 1 : 0;
  },

  // How much of the page's height the on-screen keyboard covers, 0 to 1. Unity doesn't report it on the web.
  WebPhone_KeyboardFraction: function () {
    var view = window.visualViewport;
    var page = window.innerHeight;
    if (!view || !page || view.scale > 1.01) {
      return 0;
    }
    return Math.min(1, Math.max(0, (page - view.height) / page));
  }
});
