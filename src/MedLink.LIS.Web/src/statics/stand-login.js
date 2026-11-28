/*
 * Сторінка тестового входу стенду (статична, без збірки). Працює лише при Stand:LoginEnabled=true на сервері.
 * Токен видає POST api/stand/login — це reference-токен у Redis, як у сервера ідентифікації,
 * тому API перевіряє його звичайною гібридною автентифікацією. Зберігається під 'lab.auth.stand.user'
 * (див. src/boot/stand-auth.js), окремо від сховища oidc-client.
 */
(function () {
  // База застосунку: /lab/statics/stand-login.html -> /lab/
  var base = location.pathname.replace(/statics\/stand-login\.html$/, '');
  var cfg = window.LAB_AUTH || {};
  var medlink = cfg.medlink || {};
  // Назви з db/seed/security.json (labRoles).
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
    FINANCIER: 'Фінансист',
    LAB_HEAD: 'Завідувач лабораторії',
    QUALITY_MANAGER: 'Менеджер якості',
    BACTERIOLOGIST: 'Лікар-бактеріолог',
    AUDITOR: 'Аудитор'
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
  // Швидкий вибір ролі: перший співробітник з кожною з 16 ролей (порядок: найчастіші ролі першими, далі решта).
  var quickRoles = ['LAB_TECHNICIAN', 'LAB_DOCTOR', 'LAB_ADMIN', 'PHLEBOTOMIST', 'SENIOR_NURSE', 'REGISTRAR',
    'PATHOLOGIST', 'HISTOTECHNICIAN', 'PATHOLOGY_REGISTRAR', 'COURIER', 'LOGISTICS_MAN', 'FINANCIER',
    'LAB_HEAD', 'QUALITY_MANAGER', 'BACTERIOLOGIST', 'AUDITOR'];
  function quickPick (users) {
    var box = document.getElementById('quick');
    box.textContent = '';
    quickRoles.forEach(function (code) {
      var u = users.filter(function (x) { return (x.roles || []).indexOf(code) >= 0; })[0];
      if (!u) return;
      var b = document.createElement('button');
      b.setAttribute('data-testid', 'stand-role-' + code);
      var t = document.createElement('span');
      t.textContent = roles[code];
      var sm = document.createElement('small');
      sm.textContent = u.name + (u.tenant ? ' · ' + u.tenant : '');
      b.appendChild(t); b.appendChild(sm);
      b.onclick = function () { login(u.employeeId); };
      box.appendChild(b);
    });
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
        quickPick(users);
        list.textContent = '';
        users.forEach(function (u) {
          var badges = (u.roles || []).map(function (code) { return roles[code] || code; });
          list.appendChild(button('stand-login-' + u.employeeId, u.name + (u.tenant ? ' · ' + u.tenant : ''), badges, function () { login(u.employeeId); }));
        });
        if (!users.length) list.textContent = 'Співробітників не знайдено';
      })
      .catch(function (e) { fail('Не вдалося отримати список: ' + e.message); });
  } else if (medlink.enabled !== false) {
    // Вхід стенду вимкнено: вибирати нічого, одразу до MedLink.
    localStorage.setItem('lab.auth.mode', 'medlink');
    location.href = base;
  } else {
    fail('Вхід вимкнено конфігурацією сервера');
  }
})();
