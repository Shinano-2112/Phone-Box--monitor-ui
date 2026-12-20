'use strict';

const HUB_BASE = 'http://127.0.0.1:8769';
const KEEPALIVE_ALARM = 'pb-hub-keepalive';

const tabStates = new Map(); // tabId -> { ...state, tabId, windowId, audible, lastActiveAt, fromContent }
const ports = new Map(); // tabId -> chrome.runtime.Port

let browserInfo = null;
let browserId = '';
let cmdSeq = 0;
let polling = false;
let reportTimer = 0;
let periodicReportTimer = 0;
let lastReportAt = 0;

function detectBrowser() {
  try {
    const brands = navigator.userAgentData?.brands || [];
    const names = brands.map((b) => b.brand || '').join(' ').toLowerCase();
    const ua = (navigator.userAgent || '').toLowerCase();
    if (names.includes('microsoft edge') || ua.includes('edg/')) return { name: 'Edge', slug: 'edge' };
    if (names.includes('coc coc') || names.includes('coccoc') || ua.includes('coc_coc_browser')) return { name: 'Cốc Cốc', slug: 'coccoc' };
    if (names.includes('brave') || (typeof navigator.brave !== 'undefined')) return { name: 'Brave', slug: 'brave' };
    if (names.includes('opera') || ua.includes('opr/')) return { name: 'Opera', slug: 'opera' };
    if (names.includes('vivaldi') || ua.includes('vivaldi')) return { name: 'Vivaldi', slug: 'vivaldi' };
  } catch (_) {}
  return { name: 'Chrome', slug: 'chrome' };
}

function randomSlug8() {
  const bytes = new Uint8Array(4);
  crypto.getRandomValues(bytes);
  return Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
}

async function ensureIdentity() {
  if (browserId && browserInfo) return { browserId, browserInfo };
  browserInfo = detectBrowser();
  try {
    const stored = await chrome.storage.local.get('pbBrowserId');
    if (stored && typeof stored.pbBrowserId === 'string' && stored.pbBrowserId.length > 0) {
      browserId = stored.pbBrowserId;
      return { browserId, browserInfo };
    }
  } catch (_) {}
  browserId = `${browserInfo.slug}-${randomSlug8()}`;
  try {
    await chrome.storage.local.set({ pbBrowserId: browserId });
  } catch (_) {}
  return { browserId, browserInfo };
}

function cleanTabTitle(raw) {
  return String(raw || '').replace(/^\(\d+\)\s*/, '').replace(/\s*-\s*YouTube\s*$/i, '').trim();
}

function siteFromUrl(url) {
  try {
    const h = new URL(url).hostname.toLowerCase().replace(/^www\./, '');
    if (h === 'music.youtube.com') return 'YouTube Music';
    if (h.endsWith('youtube.com') || h === 'youtu.be') return 'YouTube';
    if (h.endsWith('facebook.com') || h === 'fb.watch') return 'Facebook';
    if (h.endsWith('twitch.tv')) return 'Twitch';
    if (h.endsWith('tiktok.com')) return 'TikTok';
    if (h.endsWith('soundcloud.com')) return 'SoundCloud';
    if (h.endsWith('bilibili.com')) return 'Bilibili';
    if (h === 'open.spotify.com') return 'Spotify Web';
    return h || 'Web';
  } catch (_) {
    return 'Web';
  }
}

function updateTabState(tab, state) {
  if (!tab || typeof tab.id !== 'number') return;
  const now = Date.now();
  const prev = tabStates.get(tab.id);

  if (!state || !state.hasMedia) {
    if (tab.audible) {
      // Tab is still producing audio without content-script media element
      tabStates.set(tab.id, {
        tabId: tab.id,
        windowId: tab.windowId || 0,
        title: cleanTabTitle(tab.title) || siteFromUrl(tab.url),
        artist: siteFromUrl(tab.url),
        site: siteFromUrl(tab.url),
        url: tab.url || '',
        playing: true,
        audible: true,
        posMs: 0,
        durMs: 0,
        canSeek: false,
        volume: prev?.volume ?? 100,
        muted: !!tab.mutedInfo?.muted,
        isLive: false,
        artUrl: '',
        updatedAt: now,
        lastActiveAt: prev?.playing ? (prev.lastActiveAt || now) : now,
        fromContent: false,
      });
    } else if (prev) {
      tabStates.delete(tab.id);
    }
    scheduleReport();
    return;
  }

  const becameActive = (!prev?.playing && !!state.playing) || (!prev?.audible && !!tab.audible);
  const lastActiveAt = becameActive ? now : (prev?.lastActiveAt || now);
  tabStates.set(tab.id, {
    tabId: tab.id,
    windowId: tab.windowId ?? prev?.windowId ?? 0,
    title: state.title || cleanTabTitle(tab.title) || siteFromUrl(tab.url),
    artist: state.artist || state.site || siteFromUrl(tab.url),
    site: state.site || siteFromUrl(tab.url),
    url: state.url || tab.url || '',
    playing: !!state.playing,
    audible: !!tab.audible || !!state.playing,
    posMs: Number(state.posMs) || 0,
    durMs: Number(state.durMs) || 0,
    canSeek: !!state.canSeek,
    volume: Number.isFinite(Number(state.volume)) ? Number(state.volume) : 100,
    muted: !!state.muted || !!tab.mutedInfo?.muted,
    isLive: !!state.isLive,
    artUrl: typeof state.artUrl === 'string' ? state.artUrl : '',
    updatedAt: Number(state.updatedAt) || now,
    lastActiveAt,
    fromContent: true,
  });
  scheduleReport();
}

function schedulePeriodicReport() {
  if (periodicReportTimer) clearTimeout(periodicReportTimer);
  const delay = tabStates.size > 0 ? 3000 : 12000;
  periodicReportTimer = setTimeout(() => {
    periodicReportTimer = 0;
    reportToHub();
  }, delay);
}

function scheduleReport(delay = 350) {
  if (reportTimer) return;
  const elapsed = Date.now() - lastReportAt;
  const wait = elapsed < delay ? delay - elapsed : 80;
  reportTimer = setTimeout(() => {
    reportTimer = 0;
    reportToHub();
  }, wait);
}

async function reportToHub() {
  await ensureIdentity();
  lastReportAt = Date.now();
  const tabs = Array.from(tabStates.values());
  const payload = {
    browserId,
    browser: browserInfo.name,
    tabs,
  };
  const ctl = new AbortController();
  const timer = setTimeout(() => ctl.abort(), 2500);
  try {
    await fetch(`${HUB_BASE}/report`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(payload),
      signal: ctl.signal,
    });
  } catch (_) {
    // Hub might be stopped or starting
  } finally {
    clearTimeout(timer);
    schedulePeriodicReport();
  }
}

async function executeTabCommand(cmd) {
  const tabId = Number(cmd?.tabId);
  const action = String(cmd?.action || '');
  if (!Number.isFinite(tabId) || !action) return;

  if (action === 'focus') {
    try {
      const tab = await chrome.tabs.get(tabId);
      if (tab.windowId != null) {
        await chrome.windows.update(tab.windowId, { focused: true });
      }
      await chrome.tabs.update(tabId, { active: true });
    } catch (_) {}
    return;
  }

  try {
    await chrome.tabs.sendMessage(tabId, {
      type: 'pb-cmd',
      action,
      value: cmd.value,
    });
  } catch (_) {
    // Fallback for tabs without content script (e.g. restricted pages)
    if (action === 'mute') {
      try {
        const tab = await chrome.tabs.get(tabId);
        await chrome.tabs.update(tabId, { muted: !tab.mutedInfo?.muted });
      } catch (_) {}
    }
  }
  setTimeout(() => reportToHub(), 200);
}

async function pollCommandsLoop() {
  if (polling) return;
  polling = true;
  await ensureIdentity();
  while (polling) {
    const ctl = new AbortController();
    const timer = setTimeout(() => ctl.abort(), 16_000);
    try {
      const url = `${HUB_BASE}/commands?browserId=${encodeURIComponent(browserId)}&since=${cmdSeq}&wait=12000`;
      const r = await fetch(url, { signal: ctl.signal });
      clearTimeout(timer);
      if (!r.ok) {
        await new Promise((res) => setTimeout(res, 2000));
        continue;
      }
      const data = await r.json();
      if (Number.isFinite(Number(data?.seq)) && Number(data.seq) > cmdSeq) {
        cmdSeq = Number(data.seq);
      }
      const cmds = Array.isArray(data?.commands) ? data.commands : [];
      for (const cmd of cmds) {
        if (Number.isFinite(Number(cmd?.seq)) && Number(cmd.seq) > cmdSeq) {
          cmdSeq = Number(cmd.seq);
        }
        await executeTabCommand(cmd);
      }
    } catch (_) {
      clearTimeout(timer);
      await new Promise((res) => setTimeout(res, 2000));
    }
  }
}

async function bootstrapOpenTabs() {
  let tabs = [];
  try {
    tabs = await chrome.tabs.query({ url: ['http://*/*', 'https://*/*'] });
  } catch (_) {
    return;
  }
  for (const tab of tabs) {
    if (typeof tab.id !== 'number') continue;
    try {
      await chrome.scripting.executeScript({
        target: { tabId: tab.id, allFrames: false },
        files: ['media-bridge.js'],
      });
    } catch (_) {}
    if (tab.url && /^https:\/\/www\.youtube\.com\//i.test(tab.url)) {
      try {
        await chrome.scripting.executeScript({
          target: { tabId: tab.id, allFrames: false },
          files: ['content.js'],
          world: 'MAIN',
        });
      } catch (_) {}
    }
    try {
      const resp = await chrome.tabs.sendMessage(tab.id, { type: 'pb-get-state' });
      if (resp) updateTabState(tab, resp);
    } catch (_) {
      if (tab.audible) updateTabState(tab, null);
    }
  }
  scheduleReport(100);
}

chrome.runtime.onConnect.addListener((port) => {
  if (port.name !== 'pb-media') return;
  const tab = port.sender?.tab;
  const tabId = tab?.id;
  if (typeof tabId === 'number') {
    ports.set(tabId, port);
  }
  port.onMessage.addListener((msg) => {
    if (msg && msg.type === 'pb-state' && tab) {
      updateTabState(port.sender?.tab || tab, msg.state);
      pollCommandsLoop();
    }
  });
  port.onDisconnect.addListener(() => {
    if (typeof tabId === 'number' && ports.get(tabId) === port) {
      ports.delete(tabId);
    }
  });
});

chrome.runtime.onMessage.addListener((msg, sender) => {
  if (msg && msg.type === 'pb-state' && sender?.tab) {
    updateTabState(sender.tab, msg.state);
    pollCommandsLoop();
  }
});

chrome.tabs.onUpdated.addListener((tabId, changeInfo, tab) => {
  const tracked = tabStates.get(tabId);
  if (changeInfo.audible !== undefined || changeInfo.mutedInfo !== undefined) {
    if (tracked) {
      tracked.audible = !!tab.audible || tracked.playing;
      tracked.muted = tracked.muted || !!tab.mutedInfo?.muted;
      if (changeInfo.mutedInfo) tracked.muted = !!changeInfo.mutedInfo.muted;
      if (changeInfo.audible === true) tracked.lastActiveAt = Date.now();
      tracked.windowId = tab.windowId || tracked.windowId;
      scheduleReport();
    } else if (tab.audible) {
      updateTabState(tab, null);
    }
  } else if (changeInfo.title && tracked && !tracked.fromContent) {
    tracked.title = cleanTabTitle(tab.title) || tracked.title;
    scheduleReport();
  } else if (changeInfo.status === 'complete' && tab.url && /^https?:\/\//i.test(tab.url)) {
    chrome.tabs.sendMessage(tabId, { type: 'pb-get-state' })
      .then((resp) => { if (resp) updateTabState(tab, resp); })
      .catch(() => {});
  }
});

chrome.tabs.onActivated.addListener(({ tabId }) => {
  const tracked = tabStates.get(tabId);
  if (tracked) {
    tracked.lastActiveAt = Date.now();
    scheduleReport();
  }
});

chrome.tabs.onRemoved.addListener((tabId) => {
  ports.delete(tabId);
  if (tabStates.delete(tabId)) {
    scheduleReport(80);
  }
});

function ensureAlarm() {
  try {
    chrome.alarms.create(KEEPALIVE_ALARM, { periodInMinutes: 0.5 });
  } catch (_) {}
}

chrome.alarms.onAlarm.addListener((alarm) => {
  if (alarm?.name === KEEPALIVE_ALARM) {
    pollCommandsLoop();
    reportToHub();
  }
});

chrome.runtime.onInstalled.addListener(() => {
  ensureAlarm();
  ensureIdentity().then(() => {
    bootstrapOpenTabs();
    pollCommandsLoop();
    reportToHub();
  });
});

chrome.runtime.onStartup.addListener(() => {
  ensureAlarm();
  ensureIdentity().then(() => {
    bootstrapOpenTabs();
    pollCommandsLoop();
    reportToHub();
  });
});

// Top-level init on SW wake
ensureAlarm();
ensureIdentity().then(() => {
  bootstrapOpenTabs();
  pollCommandsLoop();
  reportToHub();
});
