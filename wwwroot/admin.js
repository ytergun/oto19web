(() => {
  const toastEl = document.getElementById('toast');
  let toastTimer = null;
  const showToast = msg => {
    if (!toastEl) return;
    toastEl.textContent = msg;
    toastEl.classList.add('show');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => toastEl.classList.remove('show'), 2600);
  };

  /* -------------------- Drag & Drop Part Image Preview -------------------- */
  const dropZone = document.getElementById('dropZone');
  const imgInput = document.getElementById('imgInput');
  const pickImgBtn = document.getElementById('pickImgBtn');
  const previewBox = document.getElementById('previewBox');
  const imgUrlInput = document.getElementById('imgUrlInput');

  const showPreviewSrc = src => {
    if (!previewBox) return;
    previewBox.replaceChildren();
    const img = document.createElement('img');
    img.src = src;
    img.alt = 'Görsel önizleme';
    previewBox.appendChild(img);
  };

  if (dropZone && imgInput) {
    if (pickImgBtn) pickImgBtn.onclick = () => imgInput.click();
    previewBox.onclick = () => imgInput.click();

    const previewFile = file => {
      if (!file) return;
      const reader = new FileReader();
      reader.onload = ev => showPreviewSrc(ev.target.result);
      reader.readAsDataURL(file);
    };

    imgInput.onchange = () => {
      if (imgInput.files?.[0]) previewFile(imgInput.files[0]);
    };

    dropZone.addEventListener('dragover', ev => {
      ev.preventDefault();
      dropZone.classList.add('drag-over');
    });
    dropZone.addEventListener('dragleave', () => dropZone.classList.remove('drag-over'));
    dropZone.addEventListener('drop', ev => {
      ev.preventDefault();
      dropZone.classList.remove('drag-over');
      const file = ev.dataTransfer?.files?.[0];
      if (!file) return;
      const dt = new DataTransfer();
      dt.items.add(file);
      imgInput.files = dt.files;
      previewFile(file);
    });
  }

  if (imgUrlInput) {
    imgUrlInput.addEventListener('change', () => {
      const val = imgUrlInput.value.trim();
      if (/^https?:\/\/\S+$/i.test(val)) showPreviewSrc(val);
    });
  }

  /* -------------------- Quick Inline Table Image Upload -------------------- */
  document.addEventListener('change', async ev => {
    const input = ev.target.closest('.quick-file-input');
    if (!input || !input.files?.[0]) return;

    const partId = input.dataset.partId;
    const labelSpan = input.parentElement?.querySelector('span');
    const prevLabel = labelSpan ? labelSpan.textContent : '';
    if (labelSpan) labelSpan.textContent = 'Yükleniyor…';

    const fd = new FormData();
    fd.append('img', input.files[0]);

    try {
      const token = document.querySelector('meta[name="csrf-token"]')?.content;
      const res = await fetch(`/admin/parca/${partId}/gorsel`, {
        method: 'POST',
        headers: { Accept: 'application/json', ...(token ? { 'X-CSRF-TOKEN': token } : {}) },
        body: fd
      });
      const data = await res.json();
      if (!res.ok || !data.ok) {
        showToast(data.error || 'Görsel yüklenemedi.');
        if (labelSpan) labelSpan.textContent = prevLabel;
        return;
      }

      const thumb = document.getElementById(`thumb-${partId}`);
      if (thumb) {
        thumb.replaceChildren();
        const img = document.createElement('img');
        img.src = data.image;
        img.alt = 'Parça görseli';
        img.className = 'admin-thumb-img';
        thumb.appendChild(img);
      }
      if (labelSpan) labelSpan.textContent = 'Değiştir';

      const missingEl = document.getElementById('missingImgCount');
      if (missingEl && typeof data.missingImages === 'number') {
        missingEl.textContent = String(data.missingImages);
      }
      showToast('Ürün görseli yüklendi ✓');
    } catch {
      if (labelSpan) labelSpan.textContent = prevLabel;
      showToast('Bağlantı hatası: görsel yüklenemedi.');
    } finally {
      input.value = '';
    }
  });
})();

