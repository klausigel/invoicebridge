'use strict';
function hasFiles(event) {
  return event.dataTransfer?.types.includes('Files');
}
function fileMedia(input, file) {
  const name = file.name.toLowerCase();
  const unknown = !file.type || file.type === 'application/octet-stream';
  if (name.endsWith('.pdf') && (unknown || file.type === 'application/pdf')) return 'application/pdf';
  if (input.id === 'payment-file' && name.endsWith('.xml')
      && (unknown || file.type === 'application/xml' || file.type === 'text/xml')) return 'application/xml';
  return '';
}
function selectFile(input, files, dropped = false) {
  const message = input.id + '-message';
  const file = files[0];
  let error;
  if (input.multiple && files.length > 1) {
    if (dropped) input.files = files;
    status(message);
    return;
  }
  if (files.length > 1) error = 'Bitte genau eine Datei auswählen.';
  else if (file && !fileMedia(input, file))
    error = input.id === 'payment-file' ? 'Bitte eine PDF- oder XML-Datei auswählen.' : 'Bitte eine PDF-Datei auswählen.';
  else if (file && (file.size === 0 || file.size > maxFileSize))
    error = 'Die Datei muss zwischen 1 Byte und 1 MiB groß sein.';
  if (error || !file) {
    input.value = '';
    status(message, error || '', error ? 'error' : '');
    return;
  }
  if (dropped) {
    const transfer = new DataTransfer();
    transfer.items.add(file);
    input.files = transfer.files;
  }
  status(message, 'Ausgewählt: ' + file.name);
}
function enableUploads(fileInputs, selected = () => {}) {
  for (const id of fileInputs) {
    const input = by(id);
    const area = input.closest('.upload');
    let depth = 0;
    input.addEventListener('change', () => { selectFile(input, input.files); selected(input); });
    area.addEventListener('dragenter', event => {
      if (!hasFiles(event)) return;
      event.preventDefault();
      depth++;
      area.setAttribute('data-dragging', '');
    });
    area.addEventListener('dragover', event => {
      if (!hasFiles(event)) return;
      event.preventDefault();
      event.dataTransfer.dropEffect = 'copy';
    });
    area.addEventListener('dragleave', () => {
      depth = Math.max(0, depth - 1);
      if (!depth) area.removeAttribute('data-dragging');
    });
    area.addEventListener('drop', event => {
      depth = 0;
      area.removeAttribute('data-dragging');
      if (!hasFiles(event)) return;
      event.preventDefault();
      selectFile(input, event.dataTransfer.files, true);
      selected(input);
    });
  }
  for (const type of ['dragover', 'drop'])
    window.addEventListener(type, event => {
      if (hasFiles(event)) event.preventDefault();
    });
}
