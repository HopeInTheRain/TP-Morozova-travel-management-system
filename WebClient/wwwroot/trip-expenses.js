export function journalToday() {
  return new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Moscow' }).format(new Date());
}

export function recordPanel(target, title, el) {
  const section = el('section', undefined, 'trip-records');
  const feedback = el('p');
  feedback.setAttribute('role', 'status');
  feedback.hidden = true;
  const body = el('div', undefined, 'stack');
  section.append(el('h3', title), feedback, body);
  target.append(section);

  function show(message, error = false) {
    feedback.textContent = message;
    feedback.className = error ? 'error' : 'muted';
    feedback.hidden = !message;
  }

  async function run(action, control) {
    show('');
    if (control) control.disabled = true;
    try { await action(); }
    catch (error) { show(error.message, true); }
    finally { if (control) control.disabled = false; }
  }

  function button(label, action, submit = false) {
    const node = el('button', label, submit ? 'button' : 'button outline');
    node.type = submit ? 'submit' : 'button';
    if (action) node.addEventListener('click', () => run(action, node));
    return node;
  }

  return { body, show, run, button };
}

export function recordInput(el, name, type, value = '') {
  const input = el('input');
  input.name = name;
  input.type = type;
  input.value = value;
  return input;
}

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
      el('strong', 'Остаток ' + money.format(budget.remainingRub)));
    for (const [currency, amount] of Object.entries(budget.totalsByCurrency))
      summary.append(el('span', 'Расходы ' + formatMoney(amount, currency)));
    const list = el('ul', undefined, 'record-list');
    for (const expense of budget.expenses) {
      const row = el('li');
      const category = categories.find(item => item.id === expense.categoryId)?.name;
      const text = [displayDate(expense.expenseDate), category, formatMoney(expense.amount, expense.currency), expense.comment];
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
    const currency = recordInput(el, 'currency', 'text', editing?.currency || 'RUB');
    currency.required = true;
    currency.maxLength = 3;
    currency.pattern = '[A-Za-z]{3}';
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
