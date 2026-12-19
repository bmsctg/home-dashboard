/* Home dashboard client. One renderer per widget key; the server pushes snapshots over SignalR.
   Plain ES2017 on purpose: TV browsers are often old WebViews. */
(function () {
  'use strict';

  var state = { snapshots: {}, locale: 'sv-SE', timeZone: undefined, night: { start: null, end: null } };
  var params = new URLSearchParams(location.search);
  if (params.get('view') === 'tv') document.body.classList.add('tv');

  // ---------- helpers ----------
  function $(sel, root) { return (root || document).querySelector(sel); }
  function esc(value) {
    return String(value == null ? '' : value).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }
  function fmt(options) {
    var o = Object.assign({}, options);
    if (state.timeZone) o.timeZone = state.timeZone;
    try { return new Intl.DateTimeFormat(state.locale, o); } catch (e) { delete o.timeZone; return new Intl.DateTimeFormat(state.locale, o); }
  }
  function hhmm(iso) { return fmt({ hour: '2-digit', minute: '2-digit' }).format(new Date(iso)); }
  function hour(iso) { return fmt({ hour: '2-digit' }).format(new Date(iso)); }
  function weekday(date) { return fmt({ weekday: 'short' }).format(date); }
  function dayKey(iso) { return fmt({ year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date(iso)); }
  function dateOnly(s) { var p = s.split('-'); return new Date(Date.UTC(+p[0], +p[1] - 1, +p[2], 12)); }
  function num(value, digits) {
    return value == null ? '–' : Number(value).toLocaleString(state.locale, { minimumFractionDigits: digits, maximumFractionDigits: digits });
  }
  function minutesUntil(iso) { return Math.round((new Date(iso) - Date.now()) / 60000); }

  function vehicleText(v) {
    if (!v.started) return 'Not departed yet';
    if (v.atStop) return 'At ' + v.nextStop + ' now';
    var next = v.nextStop + ' ' + hhmm(v.nextStopAt);
    return v.lastStop ? 'Between ' + v.lastStop + ' and ' + v.nextStop + ' · ' + next : 'On its way to ' + next;
  }

  // ---------- renderers (data -> HTML) ----------
  var renderers = {
    today: function (d) {
      state.locale = d.locale || state.locale;
      state.timeZone = d.timeZone && d.timeZone.indexOf('/') > 0 ? d.timeZone : undefined;
      state.night = { start: d.nightStart, end: d.nightEnd };
      document.documentElement.lang = state.locale.split('-')[0];
      var date = fmt({ weekday: 'long', day: 'numeric', month: 'long' }).format(new Date());
      $('#date').textContent = date + ' · v.' + d.isoWeek;
      $('#sun').innerHTML = d.sunrise
        ? '<span>🌅 ' + hhmm(d.sunrise) + '</span><span>🌇 ' + hhmm(d.sunset) + '</span><span class="muted">' + d.dayLength.slice(0, 5).replace(':', ' h ') + ' min</span>'
        : '';
      applyNight();
    },

    prayer: function (d) {
      var times = d.times.map(function (t) {
        var cls = 'prayer-time' + (t.name === d.current ? ' current' : '') + (t.isPrayer ? '' : ' muted');
        return '<span class="' + cls + '"' + (t.name === d.current ? ' aria-current="true"' : '') + '>' +
          '<span class="prayer-name">' + esc(t.name) + '</span><b>' + hhmm(t.time) + '</b></span>';
      }).join('');
      var next = '';
      if (d.next) {
        var mins = Math.max(0, minutesUntil(d.next.time));
        var wait = mins >= 60 ? Math.floor(mins / 60) + ' h ' + (mins % 60) + ' min' : mins + ' min';
        next = '<span class="prayer-next muted">' + esc(d.next.name) + ' in ' + wait + '</span>';
      }
      next += d.hasAdhan ? adhanButton() : '';
      $('#prayer').innerHTML = '<span class="prayer-icon" title="' + esc(d.city) + ' (IFIS)">🕌</span>' + times + next;
      return null;
    },

    alerts: function (d) {
      $('#alerts').innerHTML = d.items.map(function (a) {
        return '<div class="alert ' + a.severity.toLowerCase() + '"><span>' + esc(a.icon) + '</span><span>' + esc(a.text) +
          '</span><span class="label">' + (a.severity === 'Warning' ? 'Warning' : 'Info') + '</span></div>';
      }).join('');
      return null;
    },

    transit: function (d) {
      return d.stops.map(function (stop) {
        var html = '<div class="stop"><h3>' + esc(stop.name) + '</h3>';
        if (stop.error) return html + '<div class="error">' + esc(stop.error) + '</div></div>';
        html += stop.messages.slice(0, 1).map(function (m) { return '<div class="stop-message">⚠️ ' + esc(m) + '</div>'; }).join('');
        if (!stop.departures.length) return html + '<div class="muted">No departures in the next hour</div></div>';
        html += '<ul class="departures">' + stop.departures.map(function (dep) {
          var at = dep.expected || dep.scheduled;
          var mins = at ? minutesUntil(at) : null;
          var when = mins == null ? esc(dep.display) : mins <= 0 ? 'Nu' : mins < 15 ? mins + ' min' : hhmm(at);
          var late = dep.delayMinutes ? '<span class="late">+' + dep.delayMinutes + '</span>' : '';
          return '<li class="departure' + (dep.cancelled ? ' cancelled' : '') + '">' +
            '<span class="line">' + esc(dep.line) + '</span>' +
            '<span class="dest">' + esc(dep.destination) + (dep.platform ? '<span class="platform">spår ' + esc(dep.platform) + '</span>' : '') + '</span>' +
            '<span class="when">' + when + late + '</span>' +
            (dep.vehicle ? '<span class="vehicle">📍 ' + esc(vehicleText(dep.vehicle)) + '</span>' : '') +
            (dep.deviation ? '<span class="deviation">' + esc(dep.deviation) + '</span>' : '') + '</li>';
        }).join('') + '</ul>';
        return html + '</div>';
      }).join('');
    },

    calendar: function (d) {
      if (!d.events.length) return '<div class="muted">Nothing planned this week 🎉</div>';
      var days = [], byDay = {};
      d.events.forEach(function (e) {
        var k = dayKey(e.start);
        if (!byDay[k]) { byDay[k] = []; days.push({ key: k, start: e.start }); }
        byDay[k].push(e);
      });
      var todayKey = dayKey(new Date().toISOString());
      var html = days.map(function (day) {
        var label = day.key === todayKey ? 'Today' : fmt({ weekday: 'long', day: 'numeric', month: 'short' }).format(new Date(day.start));
        return '<div class="day"><h3>' + esc(label) + '</h3>' + byDay[day.key].map(function (e) {
          return '<div class="event"><span class="dot" style="background:' + esc(e.color) + '"></span>' +
            '<span class="at">' + (e.allDay ? 'All day' : hhmm(e.start)) + '</span>' +
            '<span class="title">' + esc(e.title) + (e.location ? '<span class="where">' + esc(e.location) + '</span>' : '') + '</span></div>';
        }).join('') + '</div>';
      }).join('');
      var calendars = {};
      d.events.forEach(function (e) { calendars[e.calendar] = e.color; });
      var names = Object.keys(calendars);
      if (names.length > 1) {
        html += '<div class="legend-row">' + names.map(function (n) {
          return '<span><span class="dot" style="background:' + esc(calendars[n]) + '"></span>' + esc(n) + '</span>';
        }).join('') + '</div>';
      }
      if (d.failedFeeds.length) html += '<div class="stop-message">Could not read: ' + esc(d.failedFeeds.join(', ')) + '</div>';
      return html;
    },

    weather: function (d) {
      var now = d.now;
      $('#weather-now').innerHTML = '<span class="icon">' + now.icon + '</span><span class="temp">' + num(now.temperature, 0) +
        '°</span><span class="desc">' + esc(now.description) + '<br><span class="muted">💨 ' + num(now.windSpeed, 0) +
        (now.windGust ? '–' + num(now.windGust, 0) : '') + ' m/s</span></span>';

      var hours = '<div class="hours">' + d.hourly.map(function (h) {
        return '<div class="hour"><div class="h">' + hour(h.time) + '</div><div class="i">' + h.icon + '</div><div class="t">' +
          num(h.temperature, 0) + '°</div><div class="p">' + (h.precipitation > 0.05 ? num(h.precipitation, 1) : '') + '</div></div>';
      }).join('') + '</div>';
      var days = '<div class="days">' + d.daily.map(function (day) {
        return '<div class="wday"><span class="name">' + esc(weekday(dateOnly(day.date))) + '</span><span>' + day.icon +
          '</span><span class="range">' + num(day.min, 0) + '° / ' + num(day.max, 0) + '°</span><span class="rain">' +
          (day.precipitation > 0 ? num(day.precipitation, 1) + ' mm' : '') + '</span></div>';
      }).join('') + '</div>';
      return hours + days;
    },

    'electricity-price': function (d) {
      var unit = 'kr/kWh' + (d.includesVat ? ' inkl. moms' : '');
      var head = '<div class="price-head">' +
        '<div><div class="price-now">' + num(d.current, 2) + '<small>' + unit + '</small></div>' +
        (d.currentLevel ? '<span class="level ' + d.currentLevel + '">' + levelText(d.currentLevel) + ' now</span>' : '') + '</div>' +
        '<div class="price-stat">Today <b>' + num(d.today.min, 2) + '</b> – <b>' + num(d.today.max, 2) + '</b>, avg <b>' + num(d.today.average, 2) + '</b></div>' +
        (d.cheapestWindow ? '<div class="cheapest">💰 Cheapest window <b>' + hhmm(d.cheapestWindow.start) + '–' + hhmm(d.cheapestWindow.end) +
          '</b> · ' + num(d.cheapestWindow.average, 2) + ' kr</div>' : '') +
        '</div>';

      var max = Math.max.apply(null, d.hours.map(function (h) { return h.price; }).concat([0.01]));
      var nowMs = Date.now(), seenWindow = false, prevDay = null;
      var bars = d.hours.map(function (h, i) {
        var start = new Date(h.start).getTime();
        var classes = ['bar-slot'];
        if (start + 3600000 <= nowMs) classes.push('past');
        if (h.isCurrent) classes.push('current');
        var dk = dayKey(h.start);
        if (prevDay && dk !== prevDay) classes.push('midnight');
        prevDay = dk;
        var label = '';
        if (h.inCheapestWindow) {
          classes.push('window');
          if (!seenWindow) { classes.push('window-start'); label = ' data-label="Cheapest"'; seenWindow = true; }
        }
        var heightPct = Math.max(1, Math.round(Math.max(0, h.price) / max * 100));
        return '<div class="' + classes.join(' ') + '"' + label + ' data-i="' + i + '"><div class="bar ' + h.level + '" style="height:' + heightPct + '%"></div></div>';
      }).join('');
      var axis = d.hours.map(function (h, i) {
        var hh = hour(h.start);
        return '<span>' + (i % 3 === 0 ? esc(hh) : '') + '</span>';
      }).join('');
      var legend = '<div class="chart-legend"><span><i style="background:var(--good)"></i>Cheap</span>' +
        '<span><i style="background:var(--accent)"></i>Normal</span><span><i style="background:var(--critical)"></i>Expensive</span>' +
        '<span>Outlined = now</span>' + (d.tomorrowPublished ? '' : '<span>Tomorrow\'s prices arrive after 13:00</span>') + '</div>';
      return head + '<div class="chart" data-chart="price">' + bars + '</div><div class="axis">' + axis + '</div>' + legend;
    },

    reminders: function (d) {
      if (!d.open.length) return '<div class="muted">All done ✨</div>';
      return '<ul class="reminders">' + d.open.map(function (r) {
        var cls = r.overdue ? ' overdue' : r.dueToday ? ' today' : '';
        var due = r.due ? (r.dueToday ? 'Today' : (r.overdue ? 'Overdue · ' : '') + fmt({ weekday: 'short', day: 'numeric', month: 'short' }).format(dateOnly(r.due))) : '';
        return '<li class="reminder' + cls + '"><button type="button" data-complete="' + esc(r.id) + '" aria-label="Mark done"></button>' +
          '<span class="text">' + esc(r.text) + '</span><span class="due">' + esc(due) + '</span></li>';
      }).join('') + '</ul>';
    },

    shopping: function (d) {
      function item(i, checked) {
        var qty = i.quantity ? '<span class="qty">' + esc(i.quantity) + '</span>' : '';
        return '<li class="shop-item' + (checked ? ' checked' : '') + '">' +
          '<button type="button" class="tick" data-shop="' + (checked ? 'uncheck' : 'check') + '" data-id="' + esc(i.id) + '" aria-label="' +
          (checked ? 'Put back on the list' : 'Mark bought') + '">' + (checked ? '✓' : '') + '</button>' +
          '<span class="text">' + esc(i.name) + '</span>' + qty +
          '<button type="button" class="remove" data-shop="remove" data-id="' + esc(i.id) + '" aria-label="Remove">×</button></li>';
      }
      var html = d.open.length
        ? '<ul class="shopping">' + d.open.map(function (i) { return item(i, false); }).join('') + '</ul>'
        : '<div class="muted">Nothing to buy 🎉</div>';
      if (d.checked.length) {
        html += '<details class="shop-checked"><summary>In the basket (' + d.checked.length + ')' +
          '<button type="button" class="link" data-shop="clear">Clear</button></summary>' +
          '<ul class="shopping">' + d.checked.map(function (i) { return item(i, true); }).join('') + '</ul></details>';
      }
      return html;
    },

    consumption: function (d) {
      document.body.classList.add('has-consumption');
      var w = d.powerWatts, abs = Math.abs(w || 0), kw = abs >= 1000;
      var now = w == null ? '–' : num(kw ? abs / 1000 : abs, kw ? 2 : 0);
      var label = (kw ? 'kW' : 'W') + (w < 0 ? ' exporting' : ' now');
      function period(name, p, sinceFmt) {
        if (!p) return '';
        var since = p.complete ? '' : '<span class="since">since ' + esc(sinceFmt(p.from)) + '</span>';
        return '<div class="usage"><span class="name">' + name + '</span><span class="kwh">' + num(p.kwh, p.kwh < 100 ? 1 : 0) +
          ' <small>kWh</small></span>' + since + '</div>';
      }
      var shortDate = function (iso) { return fmt({ day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' }).format(new Date(iso)); };
      return '<div class="big">' + now + '<small>' + label + '</small></div><div class="usages">' +
        period('Today', d.today, hhmm) + period('This week', d.week, shortDate) + period('This month', d.month, shortDate) + '</div>';
    },

    waste: function (d) {
      return d.upcoming.map(function (p) {
        var when = p.daysUntil === 0 ? 'Today' : p.daysUntil === 1 ? 'Tomorrow' : fmt({ weekday: 'short', day: 'numeric', month: 'short' }).format(dateOnly(p.date));
        return '<div class="pickup' + (p.daysUntil <= 1 ? ' soon' : '') + '"><span>' + esc(p.icon) + '</span><span>' + esc(p.name) +
          '</span><span class="when">' + esc(when) + '</span></div>';
      }).join('');
    },

    camera: function (d) {
      document.body.classList.add('has-camera');
      cameraTimer(d.refreshSeconds);
      var img = '<img class="camera-img" alt="' + esc(d.name) + '" src="' + esc(d.snapshotPath) + '?t=' + Date.now() + '">';
      return d.liveUrl ? '<a href="' + esc(d.liveUrl) + '" target="_blank" rel="noopener">' + img + '</a>' : img;
    }
  };

  function levelText(level) { return level === 'Cheap' ? 'Cheap' : level === 'Expensive' ? 'Expensive' : 'Normal'; }

  // ---------- snapshot handling ----------
  function apply(snapshot) {
    state.snapshots[snapshot.key] = snapshot;
    var tile = document.querySelector('[data-widget="' + snapshot.key + '"]');
    var render = renderers[snapshot.key];
    if (!render) return;

    if (tile) {
      tile.classList.remove('stale', 'loading', 'not-configured');
      tile.removeAttribute('data-note');
    }

    if (snapshot.status === 'NotConfigured') {
      if (tile) { tile.classList.add('not-configured'); $('.body', tile).textContent = snapshot.message; }
      return;
    }
    if (!snapshot.data) {
      if (tile) {
        tile.classList.add(snapshot.status === 'Loading' ? 'loading' : 'stale');
        tile.setAttribute('data-note', snapshot.status === 'Loading' ? 'Loading…' : snapshot.message || 'Unavailable');
      }
      return;
    }
    if (snapshot.status === 'Stale' && tile) {
      tile.classList.add('stale');
      tile.setAttribute('data-note', 'Updated ' + hhmm(snapshot.updatedAt) + ' · ' + (snapshot.message || ''));
    }

    var html = render(snapshot.data);
    if (tile && html != null) $('.body', tile).innerHTML = html;
  }

  function rerender(key) { if (state.snapshots[key]) apply(state.snapshots[key]); }

  // ---------- clock, night mode, timers ----------
  function tick() {
    $('#time').textContent = fmt({ hour: '2-digit', minute: '2-digit' }).format(new Date());
    applyNight();
  }

  function applyNight() {
    if (params.get('night') === 'off' || !state.night.start || state.night.start === state.night.end) {
      document.body.classList.remove('night');
      return;
    }
    var now = fmt({ hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(new Date());
    var s = state.night.start.slice(0, 5), e = state.night.end.slice(0, 5);
    var night = s < e ? now >= s && now < e : now >= s || now < e;
    document.body.classList.toggle('night', night);
  }

  var cameraInterval = null;
  function cameraTimer(seconds) {
    if (cameraInterval) return;
    cameraInterval = setInterval(function () {
      var img = $('.camera-img');
      if (img && !document.body.classList.contains('night')) img.src = img.src.replace(/t=\d+/, 't=' + Date.now());
    }, Math.max(1, seconds) * 1000);
  }

  setInterval(tick, 5000);
  setInterval(function () { rerender('transit'); rerender('prayer'); }, 20000);
  setInterval(function () { rerender('electricity-price'); }, 60000);
  tick();

  // ---------- tooltip for the price chart (hover on desktop, tap on mobile) ----------
  var tooltip = $('#tooltip');
  function showTip(target, x, y) {
    var slot = target.closest && target.closest('.bar-slot');
    var data = state.snapshots['electricity-price'];
    if (!slot || !data || !data.data) { tooltip.hidden = true; return; }
    var h = data.data.hours[+slot.getAttribute('data-i')];
    var end = new Date(new Date(h.start).getTime() + 3600000).toISOString();
    tooltip.innerHTML = fmt({ weekday: 'short' }).format(new Date(h.start)) + ' ' + hhmm(h.start) + '–' + hhmm(end) +
      ' · <b>' + num(h.price, 2) + ' kr</b> · ' + levelText(h.level) + (h.inCheapestWindow ? ' · cheapest window' : '');
    tooltip.hidden = false;
    var w = tooltip.offsetWidth;
    tooltip.style.left = Math.min(Math.max(8, x - w / 2), window.innerWidth - w - 8) + 'px';
    tooltip.style.top = (y - 44) + 'px';
  }
  document.addEventListener('mousemove', function (e) { showTip(e.target, e.clientX, e.clientY); });
  document.addEventListener('touchstart', function (e) { var t = e.touches[0]; showTip(e.target, t.clientX, t.clientY); }, { passive: true });

  // ---------- adhan ----------
  // Each screen has its own on/off (kept in this browser), off by default, so only the screens you choose play it.
  var adhan = { audio: new Audio(), current: null, blocked: null, unlocked: false };
  adhan.audio.preload = 'none';
  ['ended', 'pause'].forEach(function (type) {
    adhan.audio.addEventListener(type, function () {
      if (adhan.audio.paused || adhan.audio.ended) { adhan.current = null; rerender('prayer'); }
    });
  });
  function stored(name, value) {
    try { if (value === undefined) return localStorage.getItem(name); localStorage.setItem(name, value); } catch (e) { return null; }
  }
  function adhanOn() { return stored('adhan') === 'on'; }
  function adhanPlaying() { return adhan.current !== null && !adhan.audio.paused && !adhan.audio.ended; }

  function adhanButton() {
    var on = adhanOn(), label, title;
    if (adhanPlaying()) { label = '⏹ Stop adhan'; title = 'Stop the adhan'; }
    else if (adhan.blocked) { label = '🔊 Play adhan'; title = 'This browser blocked sound. Tap to play the ' + adhan.blocked + ' adhan.'; }
    else { label = on ? '🔔 Adhan on' : '🔕 Adhan off'; title = on ? 'Plays at each prayer time on this screen. Tap to turn off.' : 'Tap to play the adhan at prayer times on this screen.'; }
    return '<button type="button" class="adhan-toggle' + (on ? ' on' : '') + (adhan.blocked ? ' blocked' : '') +
      '" data-adhan aria-pressed="' + on + '" title="' + esc(title) + '">' + label + '</button>';
  }

  // Browsers only allow sound after someone has used the page. Starting the audio muted during a tap or key press
  // (phone tap, TV remote) unlocks it for the rest of the visit, including on iPhones.
  function unlockAudio() {
    if (adhan.unlocked || adhan.current) return;
    var a = adhan.audio;
    a.src = 'api/adhan/regular';
    a.muted = true;
    var started = a.play();
    adhan.unlocked = true;
    if (started && started.then) started.then(function () { if (!adhan.current) { a.pause(); a.muted = false; } }, function () { if (!adhan.current) a.muted = false; adhan.unlocked = false; });
    else a.muted = false;
  }

  function playAdhan(prayer) {
    var a = adhan.audio;
    adhan.blocked = null;
    a.pause();
    a.muted = false;
    a.src = 'api/adhan/' + (prayer === 'Fajr' ? 'fajr' : 'regular');
    adhan.current = prayer;
    var started = a.play();
    if (started && started.then) started.then(function () { rerender('prayer'); }, function (e) {
      adhan.current = null;
      adhan.blocked = e && e.name === 'NotAllowedError' ? prayer : null;
      if (!adhan.blocked) showProblem('Could not play the adhan. ' + (e && e.message ? e.message : ''));
      rerender('prayer');
    });
    rerender('prayer');
  }

  // Plays once per prayer, up to 3 minutes late (a sleeping screen or a reload), and never twice for the same time.
  function checkAdhan() {
    var snapshot = state.snapshots.prayer;
    var d = snapshot && snapshot.data;
    if (!adhanOn() || !d || !d.hasAdhan) return;
    var now = Date.now();
    d.times.forEach(function (t) {
      var late = now - new Date(t.time).getTime();
      var key = t.name + ' ' + t.time;
      if (!t.isPrayer || late < 0 || late > 180000 || stored('adhan-played') === key) return;
      stored('adhan-played', key);
      playAdhan(t.name);
    });
    if (adhan.blocked && !adhanPlaying() && !d.times.some(function (t) { var late = now - new Date(t.time).getTime(); return t.name === adhan.blocked && late >= 0 && late < 600000; })) {
      adhan.blocked = null;
      rerender('prayer');
    }
  }
  setInterval(checkAdhan, 5000);

  function adhanClick() {
    if (adhanPlaying()) { adhan.audio.pause(); rerender('prayer'); return; }
    if (adhan.blocked) { playAdhan(adhan.blocked); return; }
    var on = !adhanOn();
    stored('adhan', on ? 'on' : 'off');
    if (on) unlockAudio();
    rerender('prayer');
  }
  ['click', 'keydown', 'touchend'].forEach(function (type) {
    document.addEventListener(type, function () { if (adhanOn()) unlockAudio(); }, true);
  });

  // ---------- reminders and shopping list (mobile) ----------
  // The server pushes the changed tile to every screen. If live push is down, reload this page's copy instead.
  function send(method, path, body) {
    var init = { method: method, credentials: 'same-origin' };
    if (body) { init.headers = { 'Content-Type': 'application/json' }; init.body = JSON.stringify(body); }
    return fetch(path, init).then(function (r) {
      if (!r.ok) throw new Error('The server answered ' + r.status + '.');
      if (!live) setTimeout(loadSnapshots, 300);
      return r;
    }).catch(function (e) { showProblem('Could not save the change. ' + e.message); throw e; });
  }

  $('#reminder-form').addEventListener('submit', function (e) {
    e.preventDefault();
    var form = e.target;
    var body = { text: form.text.value.trim(), due: form.due.value || null };
    if (!body.text) return;
    send('POST', 'api/reminders', body).then(function () { form.reset(); }, function () {});
  });

  $('#shopping-form').addEventListener('submit', function (e) {
    e.preventDefault();
    var form = e.target;
    var body = { name: form.name.value.trim(), quantity: form.quantity.value.trim() || null };
    if (!body.name) return;
    // Keep the keyboard open for the next item.
    send('POST', 'api/shopping', body).then(function () { form.reset(); form.name.focus(); }, function () {});
  });

  var shopActions = {
    check: function (id) { return send('POST', 'api/shopping/' + encodeURIComponent(id) + '/check'); },
    uncheck: function (id) { return send('POST', 'api/shopping/' + encodeURIComponent(id) + '/uncheck'); },
    remove: function (id) { return send('DELETE', 'api/shopping/' + encodeURIComponent(id)); },
    clear: function () { return send('DELETE', 'api/shopping/checked'); }
  };

  document.addEventListener('click', function (e) {
    var target = e.target.closest ? e.target.closest('[data-complete], [data-shop], [data-adhan]') : null;
    if (!target) return;
    if (target.hasAttribute('data-adhan')) { adhanClick(); return; }
    var reminder = target.getAttribute('data-complete');
    if (reminder) { send('POST', 'api/reminders/' + encodeURIComponent(reminder) + '/complete').catch(function () {}); return; }
    var action = shopActions[target.getAttribute('data-shop')];
    if (!action) return;
    e.preventDefault(); // "Clear" sits inside <summary>; don't toggle the section.
    target.disabled = true;
    action(target.getAttribute('data-id')).catch(function () { target.disabled = false; });
  });

  // ---------- connection ----------
  // Data arrives two ways: a REST snapshot (on load, and every 30 s while live push is down) and SignalR push.
  // Either one alone fills the page, so a proxy or browser that blocks WebSockets never leaves it empty.
  var dot = $('#connection');
  var live = false;
  function setConnection(cls, title) { dot.className = 'connection ' + cls; dot.title = title; }

  function showProblem(text) {
    var box = $('#problem');
    box.textContent = text || '';
    box.hidden = !text;
  }

  function loadSnapshots() {
    return fetch('api/widgets', { cache: 'no-store', credentials: 'same-origin' })
      .then(function (r) {
        if (!r.ok) throw new Error('The server answered ' + r.status + (r.status === 403 ? ': this device\'s address is not allowed (NetworkAccess:AllowedNetworks).' : '.'));
        return r.json();
      })
      .then(function (list) { list.forEach(apply); showProblem(null); })
      .catch(function (e) { showProblem('Cannot load dashboard data. ' + e.message); });
  }

  loadSnapshots();
  setInterval(function () { if (!live) loadSnapshots(); }, 30000);

  function startPush() {
    if (!window.signalR) { setConnection('offline', 'Live updates unavailable; refreshing every 30 s'); return; }
    var connection = new signalR.HubConnectionBuilder()
      .withUrl('hubs/dashboard')
      .withAutomaticReconnect({ nextRetryDelayInMilliseconds: function (ctx) { return Math.min(30000, 1000 * Math.pow(2, ctx.previousRetryCount)); } })
      .build();

    connection.on('widget', apply);
    connection.onreconnecting(function () { live = false; setConnection('', 'Reconnecting'); });
    connection.onreconnected(function () { live = true; setConnection('online', 'Live'); });
    connection.onclose(function () { live = false; setConnection('offline', 'Offline'); setTimeout(start, 5000); });

    function start() {
      connection.start()
        .then(function () { live = true; setConnection('online', 'Live'); })
        .catch(function () { live = false; setConnection('offline', 'Live updates unavailable; refreshing every 30 s'); setTimeout(start, 15000); });
    }
    start();
  }

  try { startPush(); } catch (e) { setConnection('offline', 'Live updates unavailable; refreshing every 30 s'); }

  // A TV left on for weeks: reload nightly to pick up new releases and free memory.
  setTimeout(function () { location.reload(); }, 24 * 3600 * 1000);
})();
