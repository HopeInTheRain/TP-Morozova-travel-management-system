const get = id => document.getElementById(id);
const state = { token: sessionStorage.getItem('travelToken'), user: null, countries: [], places: [] };
const money = new Intl.NumberFormat('ru-RU', { style: 'currency', currency: 'RUB' });

function el(tag, text, className) {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  if (className) node.className = className;
  return node;
}

class ApiError extends Error {
  constructor(message, status) {
    super(message);
    this.status = status;
  }
}

async function api(path, { method = 'GET', data } = {}) {
  const headers = {};
  if (state.token) headers.Authorization = 'Bearer ' + state.token;
  if (data !== undefined) headers['Content-Type'] = 'application/json';
  const response = await fetch('/api/' + path, { method, headers, body: JSON.stringify(data) });
  const contentType = response.headers.get('Content-Type') || '';
  const payload = response.status === 204 ? null : contentType.includes('json') ? await response.json() : await response.text();
  if (response.ok) return payload;
  const message = {
    400: 'Проверьте введённые данные.', 401: 'Проверьте логин и пароль или войдите заново.',
    403: 'Недостаточно прав.', 404: 'Запись не найдена.', 409: 'Запись уже существует.',
    429: 'Слишком много попыток. Попробуйте через минуту.', 503: 'Один из сервисов недоступен.'
  };
  throw new ApiError(payload?.detail || (typeof payload === 'string' && !payload.trimStart().startsWith('<') && payload.trim()) ||
    message[response.status] || 'Запрос не выполнен.', response.status);
}

function notice(text = '', error = false) {
  const node = get('notice');
  node.textContent = text;
  node.className = error ? 'error' : '';
  node.hidden = !text;
}

async function run(action) {
  notice();
  try { await action(); } catch (error) { notice(error.message, true); }
}

async function loadCatalog() {
  [state.countries, state.places] = await Promise.all([api('CountriesApi'), api('PlacesApi')]);
  renderCatalog();
}

function renderCatalog() {
  const query = get('catalog-search').value.trim().toLocaleLowerCase('ru');
  const cards = get('country-cards');
  cards.replaceChildren();
  for (const country of state.countries) {
    const places = state.places.filter(place => place.countryId === country.countryId);
    const matches = text => (text ?? '').toLocaleLowerCase('ru').includes(query);
    if (!matches(country.countryName) && !places.some(place => matches(place.placeName))) continue;
    const card = el('article', undefined, 'card');
    card.append(el('h3', country.countryName));
    if (country.countryDescription) card.append(el('p', country.countryDescription));
    if (places.length) {
      const list = el('ul', undefined, 'places');
      for (const place of places) {
        const row = el('li');
        row.append(el('strong', place.placeName));
        if (place.placeDescription) row.append(el('p', place.placeDescription));
        row.append(el('span', money.format(place.baseCost) + ' за день', 'price'));
        list.append(row);
      }
      card.append(list);
    } else card.append(el('p', 'Места ещё не добавлены.'));
    cards.append(card);
  }
  if (!cards.children.length) cards.append(el('p', query ? 'Подходящих направлений нет.' : 'Каталог пока пуст.', 'muted'));
}

function setSession(user, token) {
  state.user = user;
  state.token = token;
  if (token) sessionStorage.setItem('travelToken', token);
  else sessionStorage.removeItem('travelToken');
  get('identity').textContent = user ? user.login + (user.role === 'Administrator' ? ' · Администратор' : '') : '';
  get('identity').hidden = !user;
  get('open-auth').hidden = Boolean(user);
  get('sign-out').hidden = !user;
}

const authForm = get('auth-form');
let registering = false;
function configureAuth(register) {
  registering = register;
  get('auth-title').textContent = register ? 'Регистрация' : 'Вход';
  get('auth-submit').textContent = register ? 'Зарегистрироваться' : 'Войти';
  get('auth-toggle').textContent = register ? 'Уже есть аккаунт' : 'Создать аккаунт';
  authForm.elements.password.autocomplete = register ? 'new-password' : 'current-password';
  get('auth-error').hidden = true;
}

function openAuth() {
  authForm.reset();
  configureAuth(false);
  get('auth-dialog').showModal();
}

get('open-auth').addEventListener('click', openAuth);
get('close-auth').addEventListener('click', () => get('auth-dialog').close());
get('auth-toggle').addEventListener('click', () => configureAuth(!registering));
get('catalog-search').addEventListener('input', renderCatalog);
authForm.addEventListener('submit', async event => {
  event.preventDefault();
  const data = Object.fromEntries(new FormData(authForm));
  const submit = get('auth-submit');
  submit.disabled = true;
  get('auth-toggle').disabled = true;
  get('auth-error').hidden = true;
  try {
    if (registering) {
      await api('auth/register', { method: 'POST', data });
      configureAuth(false);
    }
    const user = await api('auth/login', { method: 'POST', data });
    setSession(user, user.token);
    authForm.reset();
    get('auth-dialog').close();
    notice('Вы вошли как ' + user.login + '.');
  } catch (error) {
    get('auth-error').textContent = error.message;
    get('auth-error').hidden = false;
  } finally {
    submit.disabled = false;
    get('auth-toggle').disabled = false;
  }
});

get('sign-out').addEventListener('click', () => run(async () => {
  try { await api('auth/logout', { method: 'POST' }); }
  catch (error) { if (error.status !== 401) throw error; }
  setSession(null, null);
  notice('Вы вышли из аккаунта.');
}));

async function init() {
  if (state.token) {
    const token = state.token;
    try { setSession(await api('auth/session'), token); }
    catch (error) {
      setSession(null, null);
      if (error.status !== 401) notice(error.message, true);
    }
  }
  await loadCatalog();
}

run(init);
