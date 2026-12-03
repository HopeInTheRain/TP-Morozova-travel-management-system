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

export function saveDownload(blob, name) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
