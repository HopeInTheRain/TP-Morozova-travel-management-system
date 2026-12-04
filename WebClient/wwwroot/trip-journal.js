import { journalToday, recordInput, recordPanel, saveDownload } from './trip-record-ui.js';

const fileLimit = 5 * 1024 * 1024;
const photoFileName = /\.(?:jpe?g|png|gif|webp)$/i;

export function renderJournal(target, trip, { api, el, field }) {
  const documents = recordPanel(target, 'Документы', el);
  const impressions = recordPanel(target, 'Впечатления', el);
  const root = 'trips/' + trip.id;
  const documentPath = root + '/documents';
  const impressionPath = root + '/impressions';
  void documents.run(loadDocuments);
  void impressions.run(loadImpressions);

  async function loadDocuments() {
    const items = await api(documentPath);
    const list = el('ul', undefined, 'record-list');
    for (const item of items) {
      const path = documentPath + '/' + item.id;
      const row = el('li');
      row.append(el('span', item.title + ' · ' + item.documentType));
      if (photoFileName.test(item.fileName))
        row.append(documents.button('Просмотреть фото', () => previewDocument(path + '/download', item.title)));
      row.append(
        documents.button('Скачать документ', () => download(path + '/download', item.fileName)),
        documents.button('Удалить документ', () => remove(documents, path, loadDocuments, 'Удалить документ?')));
      list.append(row);
    }

    const form = el('form');
    const fields = el('div', undefined, 'fields');
    const title = recordInput(el, 'title', 'text');
    title.required = true;
    title.maxLength = 200;
    const type = recordInput(el, 'documentType', 'text');
    type.required = true;
    type.maxLength = 80;
    const file = recordInput(el, 'file', 'file');
    file.required = true;
    fields.append(field('Название документа', title), field('Тип документа', type), field('Файл до 5 МБ', file));
    const submit = bindForm(documents, form, 'Загрузить документ', async data => {
      validateFile(data.get('file'));
      await api(documentPath, { method: 'POST', data });
      await loadDocuments();
      documents.show('Документ загружен.');
    });
    form.append(fields, actions(submit));
    documents.body.replaceChildren(items.length ? list : el('p', 'Документов пока нет.'), form);
  }

  async function previewDocument(path, title) {
    const blob = await api(path, { download: true });
    const type = await photoType(blob);
    if (!type) throw new Error('Не удалось открыть этот файл как фотографию.');

    const url = URL.createObjectURL(blob.slice(0, blob.size, type));
    const image = el('img');
    image.alt = title;
    image.src = url;
    try {
      await image.decode();
    } catch {
      throw new Error('Не удалось открыть фотографию.');
    } finally {
      URL.revokeObjectURL(url);
    }

    if (!target.isConnected) return;
    const dialog = el('dialog', undefined, 'document-preview');
    dialog.setAttribute('aria-label', 'Просмотр фотографии');
    const close = documents.button('Закрыть', () => dialog.close());
    dialog.append(el('h3', title), image, close);
    dialog.addEventListener('close', () => dialog.remove(), { once: true });
    target.append(dialog);
    dialog.showModal();
  }

  async function loadImpressions() {
    drawImpressions(await api(impressionPath));
  }

  function drawImpressions(items, editing = null) {
    const list = el('ul', undefined, 'record-list');
    for (const item of items) {
      const path = impressionPath + '/' + item.id;
      const row = el('li');
      row.append(el('span', item.comment || item.photoFileName));
      if (item.photoFileName)
        row.append(impressions.button('Скачать фото', () => download(path + '/photo', item.photoFileName)));
      row.append(impressions.button('Изменить заметку', () => {
        drawImpressions(items, item);
        impressions.body.querySelector('textarea')?.focus();
      }), impressions.button('Удалить впечатление', () => remove(impressions, path, loadImpressions, 'Удалить впечатление?')));
      list.append(row);
    }
    impressions.body.replaceChildren(items.length ? list : el('p', 'Впечатлений пока нет.'));
    if (!editing && trip.endDate >= journalToday()) {
      impressions.body.append(el('p', 'Впечатления можно добавить после окончания поездки.'));
      return;
    }

    const form = el('form');
    const comment = el('textarea');
    comment.name = 'comment';
    comment.rows = 3;
    comment.maxLength = 4000;
    comment.value = editing?.comment || '';
    comment.required = Boolean(editing && !editing.photoFileName);
    form.append(field('Заметка о поездке', comment));
    if (!editing) {
      const photo = recordInput(el, 'photo', 'file');
      photo.accept = 'image/jpeg,image/png';
      form.append(field('Фото JPEG или PNG до 5 МБ', photo));
    }
    const submit = bindForm(impressions, form, editing ? 'Сохранить заметку' : 'Добавить впечатление', async data => {
      if (editing) {
        await api(impressionPath + '/' + editing.id, { method: 'PUT', data: { comment: data.get('comment') } });
      } else {
        const photo = data.get('photo');
        if (photo?.name) validateFile(photo);
        else data.delete('photo');
        if (!data.has('photo') && !String(data.get('comment')).trim())
          throw new Error('Добавь заметку или фотографию.');
        await api(impressionPath, { method: 'POST', data });
      }
      await loadImpressions();
      impressions.show('Впечатление сохранено.');
    });
    form.append(editing ? actions(submit, impressions.button('Отменить изменение', () => drawImpressions(items))) : actions(submit));
    impressions.body.append(form);
  }

  function actions(...controls) {
    const node = el('div', undefined, 'actions');
    node.append(...controls);
    return node;
  }

  function bindForm(panel, form, label, action) {
    const submit = panel.button(label, null, true);
    form.addEventListener('submit', event => {
      event.preventDefault();
      panel.run(() => action(new FormData(form)), submit);
    });
    return submit;
  }

  async function remove(panel, path, reload, prompt) {
    if (!confirm(prompt)) return;
    await api(path, { method: 'DELETE' });
    await reload();
    panel.show('Запись удалена.');
  }

  async function download(path, name) {
    const blob = await api(path, { download: true });
    saveDownload(blob, name);
  }
}

function validateFile(file) {
  if (!file?.size || file.size > fileLimit) throw new Error('Выбери непустой файл размером до 5 МБ.');
}

async function photoType(blob) {
  const header = new Uint8Array(await blob.slice(0, 12).arrayBuffer());
  const matches = signature => signature.every((byte, index) => byte === header[index]);
  if (matches([255, 216, 255])) return 'image/jpeg';
  if (matches([137, 80, 78, 71, 13, 10, 26, 10])) return 'image/png';
  const tag = new TextDecoder().decode(header);
  if (tag.startsWith('GIF87a') || tag.startsWith('GIF89a')) return 'image/gif';
  if (tag.startsWith('RIFF') && tag.slice(8, 12) === 'WEBP') return 'image/webp';
  return null;
}
