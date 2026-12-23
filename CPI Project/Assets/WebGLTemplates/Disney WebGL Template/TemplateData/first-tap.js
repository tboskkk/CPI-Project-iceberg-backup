// A browser refuses to play sound or video before the player's first tap. Unity tries a refused video again the moment a
// finger touches the screen, which is still too early, doesn't catch the second refusal, and stops the whole game with
// "NotAllowedError: play() failed". So a refused play() waits here and starts after the tap instead: to Unity it only
// looks like a slow start. While a video waits the game shows a still picture, so a message asks for the tap.
(function () {
  var media = HTMLMediaElement.prototype;
  var play = media.play;
  var pause = media.pause;
  var waiting = new Map();
  // These count as a tap for the browser. touchstart and pointerdown don't, on a touch screen.
  var taps = ["touchend", "pointerup", "mousedown", "click", "keydown"];

  function listen(on) {
    taps.forEach(function (tap) {
      window[on ? "addEventListener" : "removeEventListener"](tap, playWaiting, true);
    });
  }

  var hint = null;

  function showHint() {
    var videoWaits = Array.from(waiting.keys()).some(function (element) {
      return element instanceof HTMLVideoElement;
    });
    if (videoWaits && !hint) {
      hint = document.createElement("div");
      hint.id = "tap-to-start";
      hint.textContent = window.matchMedia("(pointer: coarse)").matches ? "Tap to start" : "Click to start";
      document.body.appendChild(hint);
    } else if (!videoWaits && hint) {
      hint.remove();
      hint = null;
    }
  }

  function wait(element, entry) {
    if (waiting.size === 0) {
      listen(true);
    }
    entry.waited = true;
    waiting.set(element, entry);
    showHint();
  }

  function take(element) {
    var entry = waiting.get(element);
    if (entry) {
      waiting.delete(element);
      if (waiting.size === 0) {
        listen(false);
      }
      showHint();
    }
    return entry;
  }

  // What the browser itself does to a play() that is stopped before it started.
  function cancel(element) {
    var entry = take(element);
    if (entry) {
      entry.reject(new DOMException("Stopped before the first tap", "AbortError"));
    }
  }

  function start(element, entry) {
    var started = play.call(element);
    if (!started) {
      entry.resolve();
      return;
    }
    started.then(entry.resolve, function (error) {
      if (error.name !== "NotAllowedError" && !entry.waited) {
        entry.reject(error);
      } else if (error.name !== "NotAllowedError" || entry.stopped) {
        // Also when the file was removed while waiting: Unity passes over an AbortError, any other one stops the game.
        entry.reject(new DOMException("Stopped before the first tap", "AbortError"));
      } else {
        wait(element, entry);
      }
    });
  }

  function playWaiting() {
    Array.from(waiting.keys()).forEach(function (element) {
      start(element, take(element));
    });
  }

  media.play = function () {
    var element = this;
    var already = waiting.get(element);
    if (already) {
      return already.promise;
    }
    var entry = { stopped: false, waited: false };
    entry.promise = new Promise(function (resolve, reject) {
      entry.resolve = resolve;
      entry.reject = reject;
    });
    element.icebergPlay = entry;
    start(element, entry);
    return entry.promise;
  };

  media.pause = function () {
    if (this.icebergPlay) {
      this.icebergPlay.stopped = true;
    }
    cancel(this);
    return pause.call(this);
  };

  // Loading another file also ends the wait.
  var load = media.load;
  media.load = function () {
    cancel(this);
    return load.call(this);
  };
})();
