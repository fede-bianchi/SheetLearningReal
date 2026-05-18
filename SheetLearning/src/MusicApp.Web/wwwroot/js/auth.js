window.SheetAuth = (function () {
  var TOKEN_KEY = 'user_data';

  (function () {
    var match = document.cookie.match(/(?:^|;\s*)user_data=([^;]*)/);
    if (match) {
      try {
        var val = decodeURIComponent(match[1]);
        var data = JSON.parse(val);
        if (data.accessToken) {
          localStorage.setItem(TOKEN_KEY, JSON.stringify({ accessToken: data.accessToken, user: data.user }));
          document.cookie = 'user_data=; path=/; max-age=0';
          document.cookie = 'auth_success=; path=/; max-age=0';
        }
      } catch (e) {}
    }
  })();

  function parseJwt(token) {
    try {
      var payload = token.split('.')[1];
      var decoded = JSON.parse(atob(payload.replace(/-/g, '+').replace(/_/g, '/')));
      return decoded;
    } catch (e) {
      return null;
    }
  }

  function getStored() {
    try {
      var raw = localStorage.getItem(TOKEN_KEY);
      return raw ? JSON.parse(raw) : null;
    } catch (e) {
      return null;
    }
  }

  function setStored(data) {
    localStorage.setItem(TOKEN_KEY, JSON.stringify(data));
  }

  function clearStored() {
    localStorage.removeItem(TOKEN_KEY);
  }

  function getToken() {
    var data = getStored();
    return data ? data.accessToken : null;
  }

  function getUser() {
    var data = getStored();
    if (!data || !data.accessToken) return null;
    var claims = parseJwt(data.accessToken);
    if (!claims) return null;
    return {
      id: claims.sub,
      email: claims.email,
      nickname: claims.nickname,
      role: claims.role,
      plan: claims.plan,
      isActive: claims.is_active === 'True'
    };
  }

  function getRole() {
    var user = getUser();
    return user ? user.role : null;
  }

  function isAuthenticated() {
    var token = getToken();
    if (!token) return false;
    var claims = parseJwt(token);
    if (!claims) return false;
    var expiry = claims.exp * 1000;
    return Date.now() < expiry;
  }

  function saveAuth(accessToken, user) {
    setStored({ accessToken: accessToken, user: user });
  }

  function redirectToLogin() {
    window.location.href = '/login';
  }

  function redirectToDashboard() {
    var role = getRole();
    window.location.href = '/dashboard';
  }

  function redirectHome() {
    window.location.href = '/';
  }

  function parseClaims() {
    var token = getToken();
    if (!token) return null;
    return parseJwt(token);
  }

  function isTeacher() {
    return getRole() === 'Insegnante';
  }

  function isStudent() {
    var role = getRole();
    return role === 'Utente' || role === 'Utente Pro';
  }

  function isAdmin() {
    return getRole() === 'Admin';
  }

  function getGreeting() {
    var user = getUser();
    if (!user) return '';
    return user.nickname || user.email || '';
  }

  function getInitials() {
    var user = getUser();
    if (!user) return '?';
    if (user.nickname) return user.nickname.charAt(0).toUpperCase();
    if (user.email) return user.email.charAt(0).toUpperCase();
    return '?';
  }

  async function apiFetch(url, options) {
    options = options || {};
    var headers = options.headers || {};
    var token = getToken();
    if (token) {
      headers['Authorization'] = 'Bearer ' + token;
    }
    if (typeof headers['Content-Type'] === 'undefined') {
      headers['Content-Type'] = 'application/json';
    }
    options.headers = headers;

    var response = await fetch(url, options);

    if (response.status === 401) {
      clearStored();
      redirectToLogin();
      throw new Error('Unauthorized');
    }

    return response;
  }

  async function login(email, password) {
    var response = await apiFetch('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ email: email, password: password })
    });

    if (!response.ok) {
      var error = await response.json();
      throw new Error(error.message || error.errorMessage || 'Login failed');
    }

    var data = await response.json();
    saveAuth(data.accessToken, data.user);
    return data;
  }

  async function register(formData) {
    var response = await apiFetch('/api/auth/register', {
      method: 'POST',
      body: JSON.stringify(formData)
    });

    if (!response.ok) {
      var error = await response.json();
      throw new Error(error.message || error.errorMessage || 'Registration failed');
    }

    var data = await response.json();
    saveAuth(data.accessToken, data.user);
    return data;
  }

  async function logout() {
    try {
      await apiFetch('/api/auth/logout', { method: 'POST' });
    } catch (e) {}
    clearStored();
    redirectHome();
  }

  return {
    getToken: getToken,
    getUser: getUser,
    getRole: getRole,
    isAuthenticated: isAuthenticated,
    saveAuth: saveAuth,
    redirectToLogin: redirectToLogin,
    redirectToDashboard: redirectToDashboard,
    redirectHome: redirectHome,
    parseClaims: parseClaims,
    isTeacher: isTeacher,
    isStudent: isStudent,
    isAdmin: isAdmin,
    getGreeting: getGreeting,
    getInitials: getInitials,
    apiFetch: apiFetch,
    login: login,
    register: register,
    logout: logout
  };
})();
