import {useCallback, useEffect, useRef, useState} from 'react';
import {api, serverNow, sessionEvents, syncClock} from '../services/api.js';

// Часы по серверу: смещение берётся из /api/time и обновляется каждые 10 минут.
export function useServerClock() {
  const [now, setNow] = useState(() => serverNow());
  useEffect(() => {
    let active = true;
    const sync = async () => {
      const sent = Date.now();
      try { const time = await api('/time', {background: true}); if (active) syncClock(time.utc, sent, Date.now()); } catch { /* keep local clock */ }
    };
    sync();
    const resync = setInterval(sync, 10 * 60 * 1000);
    const tick = setInterval(() => setNow(serverNow()), 1000);
    return () => { active = false; clearInterval(resync); clearInterval(tick); };
  }, []);
  return now;
}

const channelName = 'faiza-session';
const activityEvents = ['pointerdown', 'keydown', 'wheel', 'touchstart'];

// Блокировка рабочего места. Источник истины — сервер: он сам блокирует сеанс после простоя и отвечает 423.
// Клиент показывает экран блокировки сразу (не ждёт следующего запроса), синхронизирует вкладки и
// сообщает серверу о действиях сотрудника не чаще раза в минуту.
export function useWorkplaceLock({enabled, onRevoked}) {
  const [state, setState] = useState({supported: null, locked: false, lockedAt: null, idleSeconds: null});
  const lastActivity = useRef(Date.now()), lastReported = useRef(0), channel = useRef(null);
  const revoked = useRef(onRevoked); revoked.current = onRevoked;

  const showLocked = useCallback((lockedAt = new Date().toISOString(), broadcast = true) => {
    setState(s => s.locked ? s : {...s, locked: true, lockedAt});
    if (broadcast) channel.current?.postMessage({type: 'lock', lockedAt});
  }, []);

  useEffect(() => {
    if (!enabled) return;
    let active = true;
    api('/auth/session', {background: true}).then(session => {
      if (!active) return;
      setState({supported: true, locked: session.locked, lockedAt: session.lockedAt, idleSeconds: session.idleLockSeconds});
    }).catch(error => {
      if (!active) return;
      // Старый сервер без модели сеансов: блокировка недоступна, интерфейс об этом не притворяется.
      if (error.status === 404) setState(s => ({...s, supported: false}));
      else if (error.status === 423) showLocked(undefined, false);
    });
    return () => { active = false; };
  }, [enabled, showLocked]);

  useEffect(() => {
    if (!enabled || typeof BroadcastChannel === 'undefined') return;
    const bc = new BroadcastChannel(channelName);
    channel.current = bc;
    bc.onmessage = ({data}) => {
      if (data?.type === 'lock') showLocked(data.lockedAt, false);
      if (data?.type === 'unlock') setState(s => ({...s, locked: false, lockedAt: null}));
      if (data?.type === 'activity') lastActivity.current = Math.max(lastActivity.current, data.at || 0);
      if (data?.type === 'logout') revoked.current?.();
    };
    return () => { bc.close(); channel.current = null; };
  }, [enabled, showLocked]);

  useEffect(() => {
    if (!enabled || !sessionEvents) return;
    const locked = () => showLocked(undefined, true);
    const gone = () => revoked.current?.();
    sessionEvents.addEventListener('locked', locked);
    sessionEvents.addEventListener('revoked', gone);
    return () => { sessionEvents.removeEventListener('locked', locked); sessionEvents.removeEventListener('revoked', gone); };
  }, [enabled, showLocked]);

  useEffect(() => {
    if (!enabled || !state.supported || state.locked) return;
    const mark = () => {
      const now = Date.now();
      lastActivity.current = now;
      if (now - lastReported.current > 60_000) {
        lastReported.current = now;
        channel.current?.postMessage({type: 'activity', at: now});
        api('/auth/session/activity', {method: 'POST'}).catch(() => {});
      }
    };
    for (const name of activityEvents) window.addEventListener(name, mark, {passive: true});
    const timer = setInterval(() => {
      if (state.idleSeconds && Date.now() - lastActivity.current >= state.idleSeconds * 1000) showLocked();
    }, 5000);
    return () => { for (const name of activityEvents) window.removeEventListener(name, mark); clearInterval(timer); };
  }, [enabled, state.supported, state.locked, state.idleSeconds, showLocked]);

  const lock = useCallback(async () => {
    showLocked();
    try { await api('/auth/lock', {method: 'POST'}); } catch { /* screen is already hidden; the server locks on idle */ }
  }, [showLocked]);

  const unlock = useCallback(async password => {
    await api('/auth/unlock', {method: 'POST', body: {password}});
    lastActivity.current = Date.now();
    setState(s => ({...s, locked: false, lockedAt: null}));
    channel.current?.postMessage({type: 'unlock'});
  }, []);

  const broadcastLogout = useCallback(() => channel.current?.postMessage({type: 'logout'}), []);
  return {...state, lock, unlock, broadcastLogout};
}
