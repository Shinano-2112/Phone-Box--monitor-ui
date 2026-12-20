(() => {
  'use strict';
  if (window.__pbYtMediaKeys) return;
  window.__pbYtMediaKeys = true;

  const msProto = typeof MediaSession !== 'undefined' ? MediaSession.prototype : null;
  const origSetActionHandler = msProto && typeof msProto.setActionHandler === 'function'
    ? msProto.setActionHandler
    : null;

  let ytNext = null;
  let ytPrev = null;

  function isVisibleEnabled(el) {
    if (!el || el.disabled || el.getAttribute('aria-disabled') === 'true') return false;
    const style = window.getComputedStyle(el);
    return style.display !== 'none' && style.visibility !== 'hidden';
  }

  function handleNext(details) {
    try {
      if (location.pathname.startsWith('/shorts/')) {
        const downBtn = document.querySelector('#navigation-button-down button');
        if (isVisibleEnabled(downBtn)) {
          downBtn.click();
          return;
        }
      }
      if (typeof ytNext === 'function') {
        ytNext(details);
        return;
      }
      const nextBtn = document.querySelector('.ytp-next-button');
      if (isVisibleEnabled(nextBtn)) {
        nextBtn.click();
        return;
      }
      const firstRec = document.querySelector(
        'ytd-compact-video-renderer a#thumbnail[href*="/watch"], ytd-watch-next-secondary-results-renderer a[href*="/watch"]'
      );
      if (firstRec) firstRec.click();
    } catch (_) {}
  }

  function handlePrev(details) {
    try {
      if (location.pathname.startsWith('/shorts/')) {
        const upBtn = document.querySelector('#navigation-button-up button');
        if (isVisibleEnabled(upBtn)) {
          upBtn.click();
          return;
        }
      }
      if (typeof ytPrev === 'function') {
        ytPrev(details);
        return;
      }
      const prevBtn = document.querySelector('.ytp-prev-button');
      if (isVisibleEnabled(prevBtn)) {
        prevBtn.click();
        return;
      }
      if (window.history.length > 1) {
        window.history.back();
        return;
      }
      const video = document.querySelector('video');
      if (video) video.currentTime = 0;
    } catch (_) {}
  }

  function getMoviePlayer() {
    if (location.pathname.startsWith('/shorts/')) {
      return document.getElementById('shorts-player') || document.getElementById('movie_player') || null;
    }
    return document.getElementById('movie_player') || null;
  }

  function syncPlayerVolumeDataset() {
    const mp = getMoviePlayer();
    if (!mp || typeof mp.getVolume !== 'function') return;
    try {
      const raw = Number(mp.getVolume());
      if (!Number.isFinite(raw)) return;
      const v = Math.max(0, Math.min(100, Math.round(raw)));
      const muted = typeof mp.isMuted === 'function' ? !!mp.isMuted() : false;
      mp.dataset.pbVol = String(v);
      mp.dataset.pbMuted = muted ? '1' : '0';
    } catch (_) {}
  }

  window.addEventListener('pb-sync-vol', syncPlayerVolumeDataset, false);

  window.addEventListener('pb-media-cmd', (e) => {
    const detail = e && e.detail;
    if (!detail || !detail.action) return;
    const action = detail.action;
    try {
      if (action === 'next') {
        handleNext();
        return;
      }
      if (action === 'prev') {
        handlePrev();
        return;
      }
      const mp = getMoviePlayer();
      if (!mp) return;
      if (action === 'volume') {
        const v = Math.max(0, Math.min(100, Math.round(Number(detail.value) || 0)));
        if (typeof mp.setVolume === 'function') mp.setVolume(v);
        if (v > 0 && typeof mp.isMuted === 'function' && mp.isMuted() && typeof mp.unMute === 'function') {
          mp.unMute();
        }
        syncPlayerVolumeDataset();
      } else if (action === 'mute') {
        if (typeof detail.value === 'boolean') {
          if (detail.value && typeof mp.mute === 'function') mp.mute();
          else if (!detail.value && typeof mp.unMute === 'function') mp.unMute();
        } else if (typeof mp.isMuted === 'function') {
          if (mp.isMuted() && typeof mp.unMute === 'function') mp.unMute();
          else if (!mp.isMuted() && typeof mp.mute === 'function') mp.mute();
        }
        syncPlayerVolumeDataset();
      } else if (action === 'playpause') {
        if (typeof mp.getPlayerState === 'function' && typeof mp.playVideo === 'function' && typeof mp.pauseVideo === 'function') {
          const st = mp.getPlayerState();
          if (st === 1) mp.pauseVideo();
          else mp.playVideo();
        }
      }
    } catch (_) {}
  }, false);

  function bindHandlers() {
    if (!navigator.mediaSession || !origSetActionHandler) return;
    try { origSetActionHandler.call(navigator.mediaSession, 'nexttrack', handleNext); } catch (_) {}
    try { origSetActionHandler.call(navigator.mediaSession, 'previoustrack', handlePrev); } catch (_) {}
  }

  if (origSetActionHandler) {
    msProto.setActionHandler = function (action, handler) {
      if (action === 'nexttrack') {
        ytNext = typeof handler === 'function' && handler !== handleNext ? handler : null;
        return origSetActionHandler.call(this, 'nexttrack', handleNext);
      }
      if (action === 'previoustrack') {
        ytPrev = typeof handler === 'function' && handler !== handlePrev ? handler : null;
        return origSetActionHandler.call(this, 'previoustrack', handlePrev);
      }
      return origSetActionHandler.call(this, action, handler);
    };
  }

  bindHandlers();
  syncPlayerVolumeDataset();
  document.addEventListener('yt-navigate-finish', () => {
    setTimeout(() => { bindHandlers(); syncPlayerVolumeDataset(); }, 400);
  }, true);
  document.addEventListener('play', () => { bindHandlers(); syncPlayerVolumeDataset(); }, true);
  document.addEventListener('volumechange', syncPlayerVolumeDataset, true);
  document.addEventListener('DOMContentLoaded', () => { bindHandlers(); syncPlayerVolumeDataset(); }, { once: true });
})();
