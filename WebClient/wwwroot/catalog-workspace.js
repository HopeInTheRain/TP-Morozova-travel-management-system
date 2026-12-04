import { recordInput, recordPanel } from './trip-record-ui.js';

import { renderDirectionReport } from './direction-report.js';

export function createCatalogWorkspace({ get, api, el, field, money, choosePlace }) {
  const admin = get('admin-content');
  const suggestions = get('suggestions-content');
  const statuses = { Pending: 'На проверке', Approved: 'Одобрено', Rejected: 'Отклонено' };

  function actions(...buttons) {
    const node = el('div', undefined, 'actions');
    node.append(...buttons);
    return node;
  }

  function formFor(panel, { item, countries, onSubmit, submitLabel, onCancel }) {
    const place = countries !== undefined;
    const form = el('form');
    const fields = el('div', undefined, 'fields');
    const key = place ? 'place' : 'country';
    const name = recordInput(el, key + 'Name', 'text', item?.[key + 'Name'] ?? '');
    name.required = true;
    name.maxLength = 100;
    fields.append(field(place ? 'Название места' : 'Название страны', name));
    if (place) {
      const country = el('select');
      country.name = 'countryId';
      country.required = true;
      country.append(new Option('Выберите страну', ''), ...countries.map(value => new Option(value.countryName, value.countryId)));
      country.value = item?.countryId ?? '';
      const cost = recordInput(el, 'baseCost', 'number', item?.baseCost ?? '0');
      cost.required = true;
      cost.min = '0';
      cost.max = '99999999.99';
      cost.step = '0.01';
      fields.append(field('Страна', country), field('Цена за день, ₽', cost));
    }

    const description = el('textarea');
    description.name = key + 'Description';
    description.value = item?.[description.name] ?? '';
    description.maxLength = 1000;
    description.rows = 2;
    const submit = panel.button(submitLabel, null, true);
    const controls = actions(submit);
    if (onCancel) controls.append(panel.button('Отмена', onCancel));
    form.append(fields, field('Описание', description), controls);
    form.addEventListener('submit', event => {
      event.preventDefault();
      panel.run(async () => {
        const data = Object.fromEntries(new FormData(form));
        const label = (data[key + 'Name'] ?? '').trim();
        if (!label) throw new Error('Введи название.');
        data[key + 'Name'] = label;
        if (place) {
          data.countryId = Number(data.countryId);
          data.baseCost = Number(data.baseCost);
        }
        const idKey = key + 'Id';
        if (item?.[idKey]) data[idKey] = item[idKey];
        await onSubmit(data, form);
      }, submit);
    });
    return form;
  }

  async function openAdmin() {
    admin.replaceChildren();
    renderDirectionReport(admin, { api, el, field });
    const moderation = recordPanel(admin, 'Заявки на новые места', el);
    const catalog = recordPanel(admin, 'Страны и места', el);
    const editor = el('div', undefined, 'panel');
    const list = el('div', undefined, 'stack');
    catalog.body.append(editor, list);
    let countries = [];

    function closeEditor() { editor.replaceChildren(); }

    async function loadCatalog() {
      const [countryRows, places] = await Promise.all([api('CountriesApi'), api('PlacesApi')]);
      countries = countryRows;
      const addCountry = catalog.button('Добавить страну', () => edit(false));
      const addPlace = catalog.button('Добавить место', () => edit(true));
      addPlace.disabled = countries.length === 0;
      list.replaceChildren(actions(addCountry, addPlace));
      for (const country of countries) {
        const card = el('article', undefined, 'card panel');
        card.append(el('h3', country.countryName));
        if (country.countryDescription) card.append(el('p', country.countryDescription));
        card.append(actions(catalog.button('Изменить страну', () => edit(false, country)),
          catalog.button('Удалить страну', () => remove('CountriesApi', country.countryId, 'Удалить страну и все её места?'))));
        const placeList = el('ul', undefined, 'record-list');
        for (const place of places.filter(item => item.countryId === country.countryId)) {
          const row = el('li');
          row.append(el('span', place.placeName + ' · ' + money.format(place.baseCost)),
            catalog.button('Изменить место', () => edit(true, place)),
            catalog.button('Удалить место', () => remove('PlacesApi', place.placeId, 'Удалить место?')));
          placeList.append(row);
        }
        if (placeList.children.length) card.append(placeList);
        list.append(card);
      }
      if (!countries.length) list.append(el('p', 'Справочник пока пуст.'));
    }

    function edit(place, item = null) {
      const id = place ? item?.placeId : item?.countryId;
      const path = place ? 'PlacesApi' : 'CountriesApi';
      const form = formFor(catalog, {
        item, countries: place ? countries : undefined, submitLabel: 'Сохранить', onCancel: closeEditor,
        onSubmit: async data => {
          await api(path + (id ? '/' + id : ''), { method: id ? 'PUT' : 'POST', data });
          closeEditor();
          await loadCatalog();
          catalog.show('Справочник обновлён.');
        }
      });
      editor.replaceChildren(el('strong', place ? (id ? 'Изменение места' : 'Добавление места')
        : (id ? 'Изменение страны' : 'Добавление страны')), form);
      form.querySelector('input').focus();
    }

    async function remove(resource, id, question) {
      if (!confirm(question)) return;
      await api(resource + '/' + id, { method: 'DELETE' });
      closeEditor();
      await Promise.all([loadCatalog(), loadPending()]);
      catalog.show('Запись удалена.');
    }

    async function loadPending() {
      const pending = await api('place-suggestions/pending');
      const rows = pending.map(item => {
        const card = suggestionCard(item);
        const approve = moderation.button('Одобрить', () => review('approve'));
        const reject = moderation.button('Отклонить', () => review('reject'));
        if (item.countryId == null) {
          approve.disabled = true;
          card.append(el('p', 'Страна удалена из справочника.'));
        }
        async function review(decision) {
          approve.disabled = reject.disabled = true;
          try {
            await api('place-suggestions/' + item.id + '/' + decision, { method: 'POST' });
            await loadPending();
            if (decision === 'approve') await loadCatalog();
            moderation.show(decision === 'approve' ? 'Место опубликовано в каталоге.' : 'Заявка отклонена.');
          } finally {
            approve.disabled = item.countryId == null;
            reject.disabled = false;
          }
        }
        card.append(actions(approve, reject));
        return card;
      });
      const refresh = moderation.button('Обновить заявки', loadPending);
      moderation.body.replaceChildren(actions(refresh), ...(rows.length ? rows : [el('p', 'Заявок на проверку пока нет.')]));
    }

    await Promise.all([catalog.run(loadCatalog), moderation.run(loadPending)]);
  }

  function suggestionCard(item) {
    const card = el('article', undefined, 'card panel');
    card.append(el('h3', item.placeName), el('p', item.countryName + ' · ' + money.format(item.baseCost)));
    if (item.placeDescription) card.append(el('p', item.placeDescription));
    return card;
  }

  async function openSuggestions() {
    suggestions.replaceChildren();
    const submission = recordPanel(suggestions, 'Новое предложение', el);
    const history = recordPanel(suggestions, 'Мои предложения', el);
    async function loadHistory() {
      const items = await api('place-suggestions/mine');
      const rows = items.map(item => {
        const card = suggestionCard(item);
        card.append(el('strong', statuses[item.status] ?? item.status));
        if (item.countryId != null) card.append(actions(history.button('В маршрут', () => choosePlace(item))));
        return card;
      });
      history.body.replaceChildren(...(rows.length ? rows : [el('p', 'Предложений пока нет.')]));
    }
    await Promise.all([history.run(loadHistory), submission.run(async () => {
      const countries = await api('CountriesApi');
      if (!countries.length) {
        submission.body.append(el('p', 'Предложить место можно, когда в справочнике есть страна.'));
        return;
      }
      submission.body.append(formFor(submission, {
        countries, submitLabel: 'Отправить на проверку',
        onSubmit: async (data, form) => {
          await api('place-suggestions', { method: 'POST', data });
          form.reset();
          await history.run(loadHistory);
          submission.show('Предложение отправлено на проверку.');
        }
      }));
    })]);
  }

  function clear() {
    admin.replaceChildren();
    suggestions.replaceChildren();
  }

  return { openAdmin, openSuggestions, clear };
}
