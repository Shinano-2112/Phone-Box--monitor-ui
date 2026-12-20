(() => {
  'use strict';
  if (window.__pbMediaBridge) return;
  window.__pbMediaBridge = true;

  let port = null;
  let reconnectTimer = 0;
  let sendTimer = 0;
  let beatTimer = 0;
  let lastHasMedia = false;

  const isYouTube = /(^|\.)youtube\.com$/i.test(location.hostname);

  function getYouTubePlayerEl() {
    if (location.pathname.startsWith('/shorts/')) {
      return document.getElementById('shorts-player') || document.getElementById('movie_player') || null;
    }
    return document.getElementById('movie_player') || null;
  }

  function friendlySite() {
    const h = location.hostname.toLowerCase().replace(/^www\./, '');
    if (h === 'music.youtube.com') return 'YouTube Music';
    if (h.endsWith('youtube.com') || h === 'youtu.be') return 'YouTube';
    if (h.endsWith('facebook.com') || h === 'fb.watch') return 'Facebook';
    if (h.endsWith('twitch.tv')) return 'Twitch';
    if (h.endsWith('tiktok.com')) return 'TikTok';
    if (h.endsWith('soundcloud.com')) return 'SoundCloud';
    if (h.endsWith('bilibili.com')) return 'Bilibili';
    if (h === 'open.spotify.com') return 'Spotify Web';
    if (h.endsWith('zingmp3.vn')) return 'Zing MP3';
    if (h.endsWith('nhaccuatui.com')) return 'NhacCuaTui';
    return h || 'Web';
  }

  function cleanTitle(raw) {
    return String(raw || '')
      .replace(/^\(\d+\)\s*/, '')
      .replace(/\s*-\s*YouTube\s*$/i, '')
      .trim();
  }

  function isCandidateMedia(el) {
    if (!el) return false;
    const isPlaying = !el.paused && !el.ended && el.readyState >= 2;
    const hasSrc = !!(el.currentSrc || el.src);
    if (!hasSrc && el.readyState < 1) return false;
    const dur = el.duration;
    const isShortDeco = Number.isFinite(dur) && dur > 0 && dur < 3;
    if (el.tagName === 'AUDIO') {
      return isPlaying || hasSrc;
    }
    const r = el.getBoundingClientRect();
    const area = Math.max(0, r.width * r.height);
    if (isPlaying && !el.muted) return true;
    if (isPlaying && (!isShortDeco || area >= 10000)) return true;
    if (!isShortDeco && (area >= 12000 || el.readyState >= 1 || Number.isFinite(dur))) {
      // Ignore tiny hidden muted videos unless they are the main player
      if (el.muted && area < 4000 && !el.controls) return false;
      return true;
    }
    return false;
  }

  function findMediaEl() {
    const els = Array.from(document.querySelectorAll('video, audio'));
    if (els.length === 0) return null;

    // On YouTube, prefer main watch/shorts video if present
    if (isYouTube) {
      const activeShort = document.querySelector('ytd-reel-video-renderer[is-active] video');
      if (location.pathname.startsWith('/shorts/') && activeShort) return activeShort;
      const ytMain = document.querySelector('#movie_player video, video.html5-main-video');
      if (ytMain && (ytMain.currentSrc || ytMain.readyState >= 1)) return ytMain;
    }

    let best = null;
    let bestScore = -1;
    for (const el of els) {
      if (!isCandidateMedia(el)) continue;
      const isPlaying = !el.paused && !el.ended && el.readyState >= 2;
      const r = el.getBoundingClientRect();
      const area = Math.max(0, r.width * r.height);
      let score = 0;
      if (isPlaying && !el.muted) score += 10_000_000;
      else if (isPlaying) score += 5_000_000;
      if (el.tagName === 'AUDIO' && (el.currentSrc || el.src)) score += 1_000_000;
      if (Number.isFinite(el.duration) && el.duration > 3) score += 100_000;
      if (el.readyState >= 1) score += 10_000;
      score += Math.min(9999, Math.round(area / 50));
      if (score > bestScore) {
        bestScore = score;
        best = el;
      }
    }
    return best;
  }

  function safeHttpUrl(raw) {
    if (!raw || typeof raw !== 'string') return '';
    try {
      const u = new URL(raw, location.href);
      if (u.protocol === 'https:' || u.protocol === 'http:') return u.href;
    } catch (_) {}
    return '';
  }

  function readMeta(el) {
    const site = friendlySite();
    const h = location.hostname.toLowerCase();

    if (h === 'music.youtube.com') {
      const title = document.querySelector('.title.ytmusic-player-bar')?.textContent?.trim()
        || cleanTitle(document.title) || site;
      const artist = document.querySelector('.byline.ytmusic-player-bar')?.textContent?.trim() || site;
      const artUrl = safeHttpUrl(document.querySelector('.image.ytmusic-player-bar')?.src || '');
      return { title, artist, artUrl, site };
    }

    if (isYouTube && location.pathname.startsWith('/watch')) {
      const vid = new URLSearchParams(location.search).get('v') || '';
      const title = document.querySelector('ytd-watch-metadata h1 yt-formatted-string, h1.ytd-watch-metadata')?.textContent?.trim()
        || cleanTitle(document.title) || 'YouTube';
      const artist = document.querySelector('ytd-watch-metadata ytd-channel-name a, #owner #channel-name a')?.textContent?.trim() || 'YouTube';
      const artUrl = vid ? `https://i.ytimg.com/vi/${vid}/default.jpg` : '';
      return { title, artist, artUrl, site: 'YouTube' };
    }

    if (isYouTube && location.pathname.startsWith('/shorts/')) {
      const vid = location.pathname.split('/shorts/')[1]?.split(/[/?#]/)[0] || '';
      const active = document.querySelector('ytd-reel-video-renderer[is-active]');
      const title = active?.querySelector('h2 yt-formatted-string, h2, .title')?.textContent?.trim()
        || cleanTitle(document.title) || 'YouTube Shorts';
      const artist = active?.querySelector('#channel-name a, ytd-channel-name a')?.textContent?.trim() || 'YouTube Shorts';
      const artUrl = vid ? `https://i.ytimg.com/vi/${vid}/default.jpg` : '';
      return { title, artist, artUrl, site: 'YouTube' };
    }

    const title = cleanTitle(document.title) || site;
    const ogImg = document.querySelector('meta[property="og:image"]')?.content || '';
    const artUrl = safeHttpUrl(el?.poster || ogImg);
    return { title, artist: site, artUrl, site };
  }

  function detectIsLive(el) {
    if (!Number.isFinite(el.duration) || el.duration === Infinity) return true;
    if (isYouTube) {
      const player = document.querySelector('#movie_player.html5-video-player');
      if (player) {
        const badge = player.querySelector('.ytp-live-badge');
        if (badge && !badge.disabled && badge.getAttribute('disabled') === null) {
          const cs = getComputedStyle(badge);
          if (cs.display !== 'none' && cs.visibility !== 'hidden') return true;
        }
        if (player.classList.contains('ytp-live')) return true;
      }
    }
    return false;
  }

  function buildSnapshot() {
    const el = findMediaEl();
    if (!el) return { hasMedia: false };
    const { title, artist, artUrl, site } = readMeta(el);
    const isLive = detectIsLive(el);
    const durMs = isLive || !Number.isFinite(el.duration) || el.duration <= 0
      ? 0
      : Math.round(el.duration * 1000);
    const posMs = Number.isFinite(el.currentTime) && el.currentTime >= 0
      ? Math.round(el.currentTime * 1000)
      : 0;
    const playing = !el.paused && !el.ended && el.readyState >= 2;
    let volume = Math.round((Number.isFinite(el.volume) ? el.volume : 1) * 100);
    let muted = !!el.muted;
    if (isYouTube) {
      window.dispatchEvent(new Event('pb-sync-vol'));
      const mp = getYouTubePlayerEl();
      if (mp && mp.dataset) {
        if (mp.dataset.pbVol !== undefined && mp.dataset.pbVol !== '') {
          const pv = Number(mp.dataset.pbVol);
          if (Number.isFinite(pv)) volume = Math.max(0, Math.min(100, Math.round(pv)));
        }
        if (mp.dataset.pbMuted === '1' || mp.dataset.pbMuted === '0') {
          muted = mp.dataset.pbMuted === '1';
        }
      }
    }
    return {
      hasMedia: true,
      playing,
      posMs,
      durMs,
      canSeek: !isLive && durMs > 0,
      isLive,
      volume,
      muted,
      title,
      artist,
      site,
      artUrl,
      url: location.href,
      updatedAt: Date.now(),
    };
  }

  function scheduleHeartbeat(playing) {
    if (beatTimer) clearTimeout(beatTimer);
    beatTimer = 0;
    // Zero-overhead idle: no polling timer on non-media tabs (wake passively via capture listeners)
    if (!playing && !lastHasMedia) return;
    const delay = playing ? 2000 : 15000;
    beatTimer = setTimeout(() => {
      beatTimer = 0;
      sendSnapshotNow();
    }, delay);
  }

  function ensurePort() {
    if (port) return port;
    if (typeof chrome === 'undefined' || !chrome.runtime || !chrome.runtime.connect) return null;
    try {
      const p = chrome.runtime.connect({ name: 'pb-media' });
      p.onDisconnect.addListener(() => {
        if (port === p) port = null;
        if (!reconnectTimer && lastHasMedia) {
          reconnectTimer = setTimeout(() => {
            reconnectTimer = 0;
            sendSnapshotNow();
          }, 1500);
        }
      });
      port = p;
      return p;
    } catch (_) {
      return null;
    }
  }

  function sendSnapshotNow() {
    const snap = buildSnapshot();
    const hadMedia = lastHasMedia;
    lastHasMedia = !!snap.hasMedia;
    if (snap.hasMedia || hadMedia) {
      const p = ensurePort();
      if (p) {
        try {
          p.postMessage({ type: 'pb-state', state: snap });
        } catch (_) {
          port = null;
        }
      } else if (typeof chrome !== 'undefined' && chrome.runtime?.sendMessage) {
        try {
          chrome.runtime.sendMessage({ type: 'pb-state', state: snap });
        } catch (_) {}
      }
    }
    scheduleHeartbeat(!!snap.playing);
  }

  function scheduleSend(delay = 150) {
    if (sendTimer) return;
    sendTimer = setTimeout(() => {
      sendTimer = 0;
      sendSnapshotNow();
    }, delay);
  }

  function clickFirstMatch(selectors) {
    for (const sel of selectors) {
      const btn = document.querySelector(sel);
      if (btn && !btn.disabled && btn.getAttribute('aria-disabled') !== 'true') {
        const cs = getComputedStyle(btn);
        if (cs.display !== 'none' && cs.visibility !== 'hidden') {
          btn.click();
          return true;
        }
      }
    }
    return false;
  }

  function execCommand(action, value) {
    const el = findMediaEl();
    if (action === 'playpause') {
      if (el) {
        if (el.paused || el.ended) el.play().catch(() => {});
        else el.pause();
      } else if (isYouTube) {
        window.dispatchEvent(new CustomEvent('pb-media-cmd', { detail: { action: 'playpause' } }));
      }
      setTimeout(() => sendSnapshotNow(), 120);
      return;
    }
    if (action === 'next') {
      if (isYouTube) {
        window.dispatchEvent(new CustomEvent('pb-media-cmd', { detail: { action: 'next' } }));
      } else if (!clickFirstMatch(['[data-testid="control-button-skip-forward"]', '.skipControl__next', 'button[aria-label*="Next" i]'])) {
        if (el && Number.isFinite(el.duration)) el.currentTime = Math.min(el.duration, el.currentTime + 15);
      }
      setTimeout(() => sendSnapshotNow(), 120);
      setTimeout(() => sendSnapshotNow(), 500);
      return;
    }
    if (action === 'prev') {
      if (isYouTube) {
        window.dispatchEvent(new CustomEvent('pb-media-cmd', { detail: { action: 'prev' } }));
      } else if (!clickFirstMatch(['[data-testid="control-button-skip-back"]', '.skipControl__previous', 'button[aria-label*="Previous" i]'])) {
        if (el) el.currentTime = Math.max(0, el.currentTime - 15);
      }
      setTimeout(() => sendSnapshotNow(), 120);
      setTimeout(() => sendSnapshotNow(), 500);
      return;
    }
    if (action === 'seek') {
      const ms = Number(value);
      if (el && Number.isFinite(ms) && Number.isFinite(el.duration) && el.duration > 0) {
        el.currentTime = Math.max(0, Math.min(el.duration, ms / 1000));
      }
      setTimeout(() => sendSnapshotNow(), 120);
      return;
    }
    if (action === 'volume') {
      const v = Math.max(0, Math.min(100, Math.round(Number(value) || 0)));
      if (isYouTube) {
        window.dispatchEvent(new Event('pb-sync-vol'));
        const mp = getYouTubePlayerEl();
        const hasYtVolApi = !!(mp && mp.dataset && mp.dataset.pbVol !== undefined && mp.dataset.pbVol !== '');
        if (hasYtVolApi) {
          window.dispatchEvent(new CustomEvent('pb-media-cmd', { detail: { action: 'volume', value: v } }));
        } else {
          if (el) {
            el.volume = v / 100;
            if (v > 0 && el.muted) el.muted = false;
          }
          window.dispatchEvent(new CustomEvent('pb-media-cmd', { detail: { action: 'volume', value: v } }));
        }
      } else if (el) {
        el.volume = v / 100;
        if (v > 0 && el.muted) el.muted = false;
      }
      setTimeout(() => sendSnapshotNow(), 120);
      return;
    }
    if (action === 'mute') {
      if (isYouTube) {
        window.dispatchEvent(new Event('pb-sync-vol'));
        const mp = getYouTubePlayerEl();
        const hasYtVolApi = !!(mp && mp.dataset && mp.dataset.pbVol !== undefined && mp.dataset.pbVol !== '');
        if (hasYtVolApi) {
          window.dispatchEvent(new CustomEvent('pb-media-cmd', { detail: { action: 'mute' } }));
        } else if (el) {
          el.muted = !el.muted;
        }
      } else if (el) {
        el.muted = !el.muted;
      }
      setTimeout(() => sendSnapshotNow(), 120);
    }
  }

  if (typeof chrome !== 'undefined' && chrome.runtime?.onMessage) {
    chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
      if (!msg || typeof msg !== 'object') return false;
      if (msg.type === 'pb-get-state') {
        sendResponse(buildSnapshot());
        return true;
      }
      if (msg.type === 'pb-cmd') {
        execCommand(msg.action, msg.value);
        sendResponse({ ok: true });
        return true;
      }
      return false;
    });
  }

  const events = ['play', 'pause', 'ended', 'seeked', 'volumechange', 'loadedmetadata', 'durationchange'];
  for (const ev of events) {
    document.addEventListener(ev, () => scheduleSend(120), true);
  }
  document.addEventListener('yt-navigate-finish', () => {
    setTimeout(() => sendSnapshotNow(), 250);
    setTimeout(() => sendSnapshotNow(), 900);
  }, true);

  // Initial check (+ one-shot retry for slow YouTube SPA hydration; zero idle polling on non-media tabs)
  setTimeout(() => {
    sendSnapshotNow();
    if (isYouTube && !lastHasMedia && (location.pathname.startsWith('/watch') || location.pathname.startsWith('/shorts/'))) {
      setTimeout(() => { if (!lastHasMedia) sendSnapshotNow(); }, 1500);
    }
  }, 300);
})();
