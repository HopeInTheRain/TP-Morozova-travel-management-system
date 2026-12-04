import { journalToday, recordInput, recordPanel } from './trip-record-ui.js';

const expenseCurrencies = [
  ['RUB', 'Российский рубль'], ['EUR', 'Евро'], ['USD', 'Доллар США'],
  ['GBP', 'Фунт стерлингов'], ['CNY', 'Китайский юань'], ['JPY', 'Японская иена'],
  ['TRY', 'Турецкая лира'], ['AED', 'Дирхам ОАЭ'], ['THB', 'Таиландский бат'],
  ['VND', 'Вьетнамский донг'], ['IDR', 'Индонезийская рупия'], ['INR', 'Индийская рупия'],
  ['EGP', 'Египетский фунт'], ['KRW', 'Южнокорейская вона'], ['CHF', 'Швейцарский франк'],
  ['BYN', 'Белорусский рубль'], ['KZT', 'Казахстанский тенге'], ['AMD', 'Армянский драм'],
  ['GEL', 'Грузинский лари'], ['UZS', 'Узбекский сум']
];

export async function renderExpenses(target, trip, { api, el, field, money, displayDate }) {
  const panel = recordPanel(target, 'Расходы и бюджет', el);
  const path = 'trips/' + trip.id + '/expenses';
  await panel.run(async () => {
    const [budget, categories] = await Promise.all([api(path), api('trips/expense-categories')]);
    draw(budget, categories);
  });

  function draw(budget, categories, editing = null) {
    const summary = el('div', undefined, 'record-summary');
    summary.append(el('span', 'План ' + money.format(budget.plannedBudget)),
      el('span', (budget.unconvertedCount ? 'Расходы по известным курсам ' : 'Всего расходов ') + money.format(budget.spentRub)),
      el('strong', budget.remainingRub == null ? 'Остаток пока не рассчитан' : 'Остаток ' + money.format(budget.remainingRub)));
    const list = el('ul', undefined, 'record-list');
    for (const expense of budget.expenses) {
      const row = el('li');
      const category = categories.find(item => item.id === expense.categoryId)?.name;
      const original = formatMoney(expense.amount, expense.currency);
      const amountLabel = expense.currency === 'RUB' ? original : original +
        (expense.amountRub == null ? ' (курс недоступен)' : ' ≈ ' + money.format(expense.amountRub));
      const text = [displayDate(expense.expenseDate), category, amountLabel, expense.comment];
      row.append(el('span', text.filter(Boolean).join(' · ')),
        panel.button('Изменить расход', () => {
          draw(budget, categories, expense);
          panel.body.querySelector('input[name=amount]')?.focus();
        }),
        panel.button('Удалить расход', async () => {
          if (!confirm('Удалить этот расход?')) return;
          draw(await api(path + '/' + expense.id, { method: 'DELETE' }), categories);
          panel.show('Расход удалён.');
        }));
      list.append(row);
    }

    panel.body.replaceChildren(summary, list.children.length ? list : el('p', 'Расходов пока нет.', 'muted'));
    const today = journalToday();
    if (trip.startDate > today) {
      panel.body.append(el('p', 'Расходы можно добавить с даты начала поездки.'));
      return;
    }

    const form = el('form');
    const fields = el('div', undefined, 'fields');
    const category = el('select');
    category.name = 'categoryId';
    category.required = true;
    category.append(...categories.map(item => new Option(item.name, item.id)));
    if (editing) category.value = editing.categoryId;
    const amount = recordInput(el, 'amount', 'number', editing?.amount ?? '');
    amount.required = true;
    amount.min = '0.01';
    amount.max = '1000000000';
    amount.step = '0.01';
    const currency = el('select');
    currency.name = 'currency';
    currency.required = true;
    currency.append(...expenseCurrencies.map(([code, name]) => new Option(code + ' — ' + name, code)));
    if (editing && !expenseCurrencies.some(([code]) => code === editing.currency))
      currency.append(new Option(editing.currency, editing.currency));
    currency.value = editing?.currency ?? 'RUB';
    const date = recordInput(el, 'expenseDate', 'date', editing?.expenseDate ?? trip.startDate);
    date.required = true;
    date.min = trip.startDate;
    date.max = trip.endDate < today ? trip.endDate : today;
    const comment = recordInput(el, 'comment', 'text', editing?.comment || '');
    comment.maxLength = 1000;
    fields.append(field('Категория', category), field('Сумма', amount), field('Валюта', currency),
      field('Дата расхода', date), field('Комментарий к расходу', comment));
    const actions = el('div', undefined, 'actions');
    const submit = panel.button(editing ? 'Сохранить расход' : 'Добавить расход', null, true);
    actions.append(submit);
    if (editing) actions.append(panel.button('Отменить изменение', () => draw(budget, categories)));
    form.append(fields, actions);
    form.addEventListener('submit', event => {
      event.preventDefault();
      panel.run(async () => {
        const data = Object.fromEntries(new FormData(form));
        data.categoryId = Number(data.categoryId);
        data.amount = Number(data.amount);
        const result = await api(path + (editing ? '/' + editing.id : ''), { method: editing ? 'PUT' : 'POST', data });
        draw(editing ? result : result.budget, categories);
        panel.show('Расход сохранён.');
      }, submit);
    });
    panel.body.append(form);
  }
}

function formatMoney(amount, currency) {
  return new Intl.NumberFormat('ru-RU', { style: 'currency', currency }).format(amount);
}
