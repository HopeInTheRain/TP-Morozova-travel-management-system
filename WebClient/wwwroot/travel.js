import { retryGet } from './retry-get.mjs';
import { renderExpenses } from './trip-expenses.js?v=expense-currency';
import { renderJournal } from './trip-journal.js';

import { createCatalogWorkspace } from './catalog-workspace.js';

import { journalToday } from './trip-record-ui.js';

const get = id => document.getElementById(id);
const state = { token: sessionStorage.getItem('travelToken'), user: null, countries: [], places: [], privatePlaces: [] };
const money = new Intl.NumberFormat('ru-RU', { style: 'currency', currency: 'RUB' });

function el(tag, text, className) {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  if (className) node.className = className;
  return node;
}

function button(text, action) {
  const node = el('button', text, 'button outline');
  node.type = 'button';
  node.addEventListener('click', () => run(action));
  return node;
}

function field(text, control) {
  const label = el('label', text);
  label.append(control);
  return label;
}

class ApiError extends Error {
  constructor(message, status) {
    super(message);
    this.status = status;
  }
}

async function api(path, { method = 'GET', data, download = false } = {}) {
  const headers = {};
  if (state.token) headers.Authorization = 'Bearer ' + state.token;
  const multipart = data instanceof FormData;
  if (data !== undefined && !multipart) headers['Content-Type'] = 'application/json';
  const response = await fetch('/api/' + path, { method, headers, body: multipart ? data : JSON.stringify(data) });
  if (response.ok && download) return response.blob();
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
  const loading = get('catalog-loading');
  const retry = get('catalog-retry');
  loading.hidden = false;
  retry.hidden = true;
  try {
    [state.countries, state.places] = await Promise.all([
      retryGet(() => api('CountriesApi')), retryGet(() => api('PlacesApi'))
    ]);
    state.countries.sort((left, right) => left.countryName.localeCompare(right.countryName, 'ru'));
    renderCatalog();
  } catch (error) {
    retry.hidden = false;
    throw error;
  } finally { loading.hidden = true; }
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
  document.querySelectorAll('[data-traveler]').forEach(node => { node.hidden = user?.role !== 'Traveler'; });
  document.querySelectorAll('[data-admin]').forEach(node => { node.hidden = user?.role !== 'Administrator'; });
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
  resetPlanner();
  get('trip-list').replaceChildren();
  clearDetail();
  catalogWorkspace.clear();
  await show('catalog');
  notice('Вы вышли из аккаунта.');
}));

const tripForm = get('trip-form');
const formattedDate = new Intl.DateTimeFormat('ru-RU', { dateStyle: 'medium', timeZone: 'UTC' });
const displayDate = date => formattedDate.format(new Date(date + 'T00:00:00Z'));
let currentQuote = null;
let sessionGeneration = 0;

const catalogWorkspace = createCatalogWorkspace({ get, api, el, field, money, choosePlace });

async function show(page) {
  for (const panel of document.querySelectorAll('[data-panel]')) panel.hidden = panel.id !== page;
  for (const item of document.querySelectorAll('[data-page]')) {
    item.classList.toggle('active', item.dataset.page === page);
    if (item.dataset.page === page) item.setAttribute('aria-current', 'page');
    else item.removeAttribute('aria-current');
  }
  if (page === 'catalog') await loadCatalog();
  if (page === 'planner') {
    const generation = sessionGeneration;
    const [privatePlaces] = await Promise.all([api('place-suggestions/mine'), loadCatalog()]);
    if (generation !== sessionGeneration) return;
    state.privatePlaces = privatePlaces;
    renderPersonalPlaces();
    const stops = get('stops');
    if (!stops.children.length) addStop();
    else for (const row of stops.children) refreshPlaceChoices(row, true);
    clearQuote();
  }
  if (page === 'history') await loadHistory();
  if (page === 'suggestions' && state.user?.role === 'Traveler') await catalogWorkspace.openSuggestions();
  if (page === 'admin' && state.user?.role === 'Administrator') await catalogWorkspace.openAdmin();
}

function clearQuote() {
  currentQuote = null;
  get('quote').textContent = '';
  get('quote-error').hidden = true;
  get('save-trip').disabled = true;
}

function resetPlanner() {
  sessionGeneration++;
  state.privatePlaces = [];
  renderPersonalPlaces();
  clearQuote();
  tripForm.reset();
  get('stops').replaceChildren();
}

function addStop() {
  const list = get('stops');
  if (list.children.length >= 30) return notice('В маршрут можно добавить до 30 остановок.', true);
  const row = el('div', undefined, 'fields stop');
  const country = el('select');
  const place = el('select');
  const arrival = el('input');
  const days = el('input');
  country.required = place.required = arrival.required = days.required = true;
  country.name = 'countryId';
  place.name = 'placeId';
  arrival.name = 'arrivalDate';
  arrival.type = 'date';
  arrival.value = tripForm.elements.startDate.value;
  days.name = 'days';
  days.type = 'number';
  days.min = '1';
  days.max = '366';
  days.value = '1';
  country.append(new Option('Выберите страну', ''), ...state.countries.map(item => new Option(item.countryName, item.countryId)));
  country.addEventListener('change', () => {
    refreshPlaceChoices(row);
    clearQuote();
  });
  row.append(field('Страна', country), field('Место', place), field('Дата прибытия', arrival), field('Дней', days),
    button('Убрать', () => {
      row.remove();
      if (!list.children.length) addStop();
      else syncArrivalDates();
      clearQuote();
    }));
  list.append(row);
  refreshPlaceChoices(row);
  syncArrivalDates();
}

function syncArrivalDates() {
  let next = tripForm.elements.startDate.value;
  for (const row of get('stops').children) {
    const arrival = row.querySelector('[name="arrivalDate"]');
    if (!row.dataset.manualArrival) arrival.value = next;
    const days = Number(row.querySelector('[name="days"]').value);
    if (!arrival.value || !Number.isInteger(days) || days < 1 || days > 366) {
      next = '';
      continue;
    }
    const following = new Date(Date.parse(arrival.value + 'T00:00:00Z') + days * 86_400_000);
    next = Number.isNaN(following.getTime()) || following.getUTCFullYear() > 9999
      ? '' : following.toISOString().slice(0, 10);
  }
}

function refreshPlaceChoices(row, preserve = false) {
  const countryId = Number(row.querySelector('[name="countryId"]').value);
  const place = row.querySelector('[name="placeId"]');
  let selected = preserve ? place.value : '';
  const common = state.places.filter(item => item.countryId === countryId);
  const personal = state.privatePlaces.filter(item => item.countryId === countryId);
  const publishedIds = new Set(common.map(item => item.placeId));
  const published = personal.find(item => 'mine:' + item.id === selected && publishedIds.has(item.publishedPlaceId));
  if (published) selected = String(published.publishedPlaceId);
  const visiblePersonal = personal.filter(item => !publishedIds.has(item.publishedPlaceId));
  place.replaceChildren(new Option('Выберите место', ''),
    ...common.map(item => new Option(item.placeName, item.placeId)),
    ...visiblePersonal.map(item => new Option(item.placeName + (
      item.status === 'Pending' ? ' (личное, на проверке)' : ' (личное)'), 'mine:' + item.id)));
  if (Array.from(place.options).some(option => option.value === selected)) place.value = selected;
}

function renderPersonalPlaces() {
  const shortcuts = get('personal-place-shortcuts');
  shortcuts.replaceChildren();
  const publicIds = new Set(state.places.map(place => place.placeId));
  const items = state.privatePlaces.filter(item => item.countryId && !publicIds.has(item.publishedPlaceId));
  shortcuts.hidden = items.length === 0;
  for (const item of items) {
    shortcuts.append(button(item.placeName + ' · ' + item.countryName, () => choosePlace(item)));
  }
}

async function choosePlace(item) {
  if (get('planner').hidden) await show('planner');
  if (!state.countries.some(country => country.countryId === item.countryId))
    throw new Error('Этой страны больше нет в справочнике.');
  const stops = get('stops');
  const existing = Array.from(stops.children);
  const publicPlace = state.places.find(place => place.placeId === item.publishedPlaceId && place.countryId === item.countryId);
  const value = publicPlace ? String(publicPlace.placeId) : 'mine:' + item.id;
  let row = existing.find(stop => stop.querySelector('[name="placeId"]').value === value)
    ?? existing.find(stop => !stop.querySelector('[name="placeId"]').value);
  if (!row) {
    if (existing.length >= 30) throw new Error('В маршрут можно добавить до 30 остановок.');
    addStop();
    row = stops.lastElementChild;
  }
  row.querySelector('[name="countryId"]').value = item.countryId;
  refreshPlaceChoices(row);
  const select = row.querySelector('[name="placeId"]');
  if (!Array.from(select.options).some(option => option.value === value))
    throw new Error('Место сейчас недоступно. Обнови список предложений.');
  select.value = value;
  select.focus();
  clearQuote();
}

function tripInput() {
  const fields = tripForm.elements;
  return {
    startDate: fields.startDate.value,
    endDate: fields.endDate.value,
    plannedBudget: Number(fields.plannedBudget.value),
    stops: Array.from(get('stops').children, row => {
      const read = name => row.querySelector('[name="' + name + '"]').value;
      const selected = read('placeId');
      const reference = selected.startsWith('mine:') ? { suggestionId: Number(selected.slice(5)) } : { placeId: Number(selected) };
      return { countryId: Number(read('countryId')), ...reference,
        arrivalDate: read('arrivalDate'), days: Number(read('days')) };
    })
  };
}

function clearDetail() {
  get('trip-detail').replaceChildren();
  get('trip-detail').hidden = true;
}

function statusBadge(trip) {
  const today = journalToday();
  const fallback = today < trip.startDate ? 'planned' : today <= trip.endDate ? 'inProgress' : 'completed';
  const status = trip.status ?? fallback;
  const labels = { planned: 'Запланирована', inProgress: 'В процессе', completed: 'Завершена' };
  return el('span', labels[status] ?? labels[fallback], 'trip-status ' + status);
}

async function loadHistory() {
  const generation = sessionGeneration;
  const trips = await api('trips');
  if (generation !== sessionGeneration) return;
  const list = get('trip-list');
  list.replaceChildren();
  clearDetail();
  if (!trips.length) list.append(el('p', 'Сохранённых поездок пока нет.', 'muted'));
  for (const trip of trips) {
    const card = el('article', undefined, 'card trip-card');
    const info = el('div');
    const labels = trip.stops.map(stop => stop.countryName);
    info.append(el('h3', [...new Set(labels)].join(' → ')), el('p', displayDate(trip.startDate) + ' — ' + displayDate(trip.endDate)));
    card.append(info, statusBadge(trip), el('strong', money.format(trip.totalCost)), button('Открыть маршрут', () => openTrip(trip.id)));
    list.append(card);
  }
}

async function openTrip(id) {
  const generation = sessionGeneration;
  const trip = await api('trips/' + id);
  if (generation !== sessionGeneration) return;
  const detail = get('trip-detail');
  const route = el('ol', undefined, 'route-items');
  for (const stop of trip.stops) {
    const line = [stop.countryName, stop.placeName, displayDate(stop.arrivalDate), stop.days + ' дн.', money.format(stop.cost)];
    route.append(el('li', line.join(' · ')));
  }
  detail.replaceChildren(el('h2', 'Маршрут'), statusBadge(trip), el('p', 'Плановый бюджет ' + money.format(trip.plannedBudget)),
    el('strong', 'Стоимость ' + money.format(trip.totalCost)), route);
  detail.hidden = false;
  void renderExpenses(detail, trip, { api, el, field, money, displayDate });
  renderJournal(detail, trip, { api, el, field });
}

for (const item of document.querySelectorAll('[data-page]'))
  item.addEventListener('click', () => run(() => show(item.dataset.page)));
get('add-stop').addEventListener('click', () => addStop());
tripForm.addEventListener('input', event => {
  if (event.target.name === 'arrivalDate') {
    const row = event.target.closest('.stop');
    if (event.target.value) row.dataset.manualArrival = 'true';
    else delete row.dataset.manualArrival;
  }
  if (['startDate', 'days', 'arrivalDate'].includes(event.target.name)) syncArrivalDates();
  clearQuote();
});
tripForm.addEventListener('submit', event => {
  event.preventDefault();
  run(async () => {
    if (!get('stops').children.length) return;
    clearQuote();
    const data = tripInput();
    const snapshot = JSON.stringify(data);
    const generation = sessionGeneration;
    const submit = get('get-quote');
    submit.disabled = true;
    try {
      const result = await api('trips/quote', { method: 'POST', data });
      if (generation !== sessionGeneration || snapshot !== JSON.stringify(tripInput())) return;
      currentQuote = snapshot;
      get('quote').textContent = 'Стоимость ' + money.format(result.totalCost);
      get('save-trip').disabled = false;
    } catch (error) {
      if (generation !== sessionGeneration || snapshot !== JSON.stringify(tripInput())) return;
      get('quote-error').textContent = error.message;
      get('quote-error').hidden = false;
    } finally { submit.disabled = false; }
  });
});
get('save-trip').addEventListener('click', () => run(async () => {
  if (!currentQuote || !tripForm.reportValidity()) return;
  const save = get('save-trip');
  save.disabled = true;
  const generation = sessionGeneration;
  let trip;
  try { trip = await api('trips', { method: 'POST', data: JSON.parse(currentQuote) }); }
  catch (error) {
    if (generation === sessionGeneration && currentQuote) save.disabled = false;
    throw error;
  }
  if (generation !== sessionGeneration) return;
  resetPlanner();
  await show('history');
  await openTrip(trip.id);
  notice('Маршрут сохранён.');
}));

async function init() {
  if (state.token) {
    const token = state.token;
    try { setSession(await retryGet(() => api('auth/session')), token); }
    catch (error) {
      setSession(null, null);
      if (error.status !== 401) notice(error.message, true);
    }
  }
  await loadCatalog();
}

get('catalog-retry').addEventListener('click', () => run(loadCatalog));

run(init);
