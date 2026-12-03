import { journalToday, recordInput, recordPanel, saveDownload } from './trip-record-ui.js';

export function renderDirectionReport(target, { api, el, field }) {
  const panel = recordPanel(target, 'Популярные направления', el);
  const form = el('form');
  const fields = el('div', undefined, 'fields');
  const today = journalToday();
  const from = recordInput(el, 'from', 'date', today.slice(0, 7) + '-01');
  const to = recordInput(el, 'to', 'date', today);
  from.required = to.required = true;
  const result = el('div');
  result.setAttribute('aria-live', 'polite');
  let lastPeriod = null;
  const exportButton = panel.button('Скачать CSV', async () => {
    if (!lastPeriod) return;
    const { query, start, end } = lastPeriod;
    const blob = await api('reports/directions/export?' + query, { download: true });
    saveDownload(blob, 'directions-' + start + '-' + end + '.csv');
  });
  exportButton.disabled = true;
  const submit = panel.button('Сформировать отчёт', null, true);
  fields.append(field('С', from), field('По', to), submit, exportButton);
  form.append(fields);
  panel.body.append(form, result);

  function invalidate() {
    lastPeriod = null;
    exportButton.disabled = true;
    result.replaceChildren();
  }
  form.addEventListener('input', invalidate);
  form.addEventListener('submit', event => {
    event.preventDefault();
    panel.run(async () => {
      invalidate();
      const start = from.value;
      const end = to.value;
      if (start > end) throw new Error('Дата начала должна быть не позже даты окончания.');
      const query = new URLSearchParams({ from: start, to: end }).toString();
      let report;
      try { report = await api('reports/directions?' + query); }
      catch (error) {
        if (error.status === 404) throw new Error('API отчётов недоступен. Проверь версию TripService.');
        throw error;
      }
      if (from.value !== start || to.value !== end) return;
      if (!report.directions.length) result.append(el('p', 'За этот период поездок нет.'));
      else {
        const table = el('table', undefined, 'report-table');
        const header = table.createTHead().insertRow();
        for (const label of ['Страна', 'Поездки']) {
          const heading = el('th', label);
          heading.scope = 'col';
          header.append(heading);
        }
        const rows = table.createTBody();
        for (const item of report.directions)
          rows.insertRow().append(el('td', item.countryName), el('td', item.tripCount));
        result.append(table);
      }
      lastPeriod = { query, start, end };
      exportButton.disabled = false;
    }, submit);
  });
}
