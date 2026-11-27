/*
 * Stand test sign-in page (static, no build step). Shown only when the server sets Stand:LoginEnabled=true.
 * The token comes from POST api/stand/login and is a Redis reference token like the identity server's,
 * so the API checks it through the usual hybrid authentication. It is kept under 'lab.auth.stand.user'
 * (see src/boot/stand-auth.js), apart from the oidc-client store.
 */
(function () {
  // App base: /lab/statics/stand-login.html -> /lab/
  var base = location.pathname.replace(/statics\/stand-login\.html$/, '');
  var cfg = window.LAB_AUTH || {};
  var medlink = cfg.medlink || {};
  // Captions from db/seed/security.json (labRoles).
  var roles = {
    LAB_ADMIN: 'Адміністратор лабораторії',
    LAB_DOCTOR: 'Лікар-лаборант / завідувач КДЛ',
    PATHOLOGIST: 'Лікар-патологоанатом',
    LAB_TECHNICIAN: 'Фельдшер-лаборант',
    HISTOTECHNICIAN: 'Лаборант-гістолог',
    PHLEBOTOMIST: 'Медсестра пункту забору',
    SENIOR_NURSE: 'Старша медсестра',
    COURIER: "Кур'єр",
    LOGISTICS_MAN: 'Логіст',
    REGISTRAR: 'Реєстратор',
    PATHOLOGY_REGISTRAR: 'Реєстратор прийому патоморфології',
    FINANCIER: 'Фінансист'
  };
  function fail (msg) { document.getElementById('err').textContent = msg; }
  function button (testId, title, badges, onClick) {
    var b = document.createElement('button');
    b.setAttribute('data-testid', testId);
    var name = document.createElement('span');
    name.textContent = title;
    b.appendChild(name);
    if (badges.length) {
      var box = document.createElement('span');
      box.className = 'roles';
      badges.forEach(function (text) {
        var r = document.createElement('span');
        r.className = 'role';
        r.textContent = text;
        box.appendChild(r);
      });
      b.appendChild(box);
    }
    b.onclick = onClick;
    return b;
  }
  function login (employeeId) {
    fail('');
    fetch(base + 'api/stand/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ employeeId: employeeId }) })
      .then(function (r) { if (!r.ok) throw new Error('HTTP ' + r.status); return r.json(); })
      .then(function (t) {
        var user = { access_token: t.access_token, token_type: 'Bearer', expires_at: t.expires_at, profile: { sub: t.sub } };
        localStorage.setItem('lab.auth.stand.user', JSON.stringify(user));
        localStorage.setItem('marvel.authenticated', true);
        localStorage.removeItem('lab.auth.mode');
        location.href = base;
      })
      .catch(function (e) { fail('Помилка входу: ' + e.message); });
  }

  if (medlink.enabled !== false) {
    document.getElementById('medlink').hidden = false;
    document.getElementById('medlink-login').onclick = function () {
      localStorage.setItem('lab.auth.mode', 'medlink');
      localStorage.removeItem('lab.auth.stand.user');
      location.href = base;
    };
  }
  if (cfg.stubEnabled) {
    document.getElementById('stub').hidden = false;
    fetch(base + 'api/stand/users')
      .then(function (r) { if (!r.ok) throw new Error('HTTP ' + r.status); return r.json(); })
      .then(function (users) {
        var list = document.getElementById('list');
        list.textContent = '';
        users.forEach(function (u) {
          var badges = (u.roles || []).map(function (code) { return roles[code] || code; });
          list.appendChild(button('stand-login-' + u.employeeId, u.name + (u.tenant ? ' · ' + u.tenant : ''), badges, function () { login(u.employeeId); }));
        });
        if (!users.length) list.textContent = 'Співробітників не знайдено';
      })
      .catch(function (e) { fail('Не вдалося отримати список: ' + e.message); });
  } else if (medlink.enabled !== false) {
    // Stand sign-in is off: nothing to choose here, go straight to MedLink.
    localStorage.setItem('lab.auth.mode', 'medlink');
    location.href = base;
  } else {
    fail('Вхід вимкнено конфігурацією сервера');
  }
})();
