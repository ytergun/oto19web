(() => {
  const STORAGE_KEY = 'oto19list';

  const getCart = () => {
    try {
      const raw = JSON.parse(localStorage.getItem(STORAGE_KEY));
      return Array.isArray(raw) ? raw.filter(item => window.OTO19_BRANDS.includes(item?.brand)) : [];
    } catch {
      return [];
    }
  };

  const saveCart = list => {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(list));
    } catch {}
    updateBadge();
  };

  const updateBadge = () => {
    const cnt = document.getElementById('cnt');
    if (cnt) cnt.textContent = getCart().reduce((sum, item) => sum + (Number(item.qty) || 1), 0);
  };

  const toastEl = document.getElementById('toast');
  let toastTimer = null;
  const showToast = msg => {
    if (!toastEl) return;
    toastEl.textContent = msg;
    toastEl.classList.add('show');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => toastEl.classList.remove('show'), 2400);
  };

  const addItemToCart = (item, qty = 1) => {
    const list = getCart();
    const cleanQty = Math.max(1, parseInt(qty, 10) || 1);
    const existing = list.find(i => String(i.id) === String(item.id));
    if (existing) {
      existing.qty = (Number(existing.qty) || 0) + cleanQty;
      if (item.image) existing.image = item.image;
      if (item.brand) existing.brand = item.brand;
    } else {
      list.push({
        id: String(item.id),
        name: item.name,
        oem: item.oem || '',
        brand: item.brand || '',
        image: item.image || '',
        qty: cleanQty
      });
    }
    saveCart(list);
    showToast(`"${item.name}" sipariş listenize eklendi (${cleanQty} adet)`);
  };

  updateBadge();

  /* -------------------- Product Card Quick Add -------------------- */
  document.addEventListener('click', ev => {
    const btn = ev.target.closest('.add');
    if (!btn) return;
    addItemToCart({
      id: btn.dataset.id,
      name: btn.dataset.name,
      oem: btn.dataset.oem,
      brand: btn.dataset.brand,
      image: btn.dataset.image
    }, 1);
    const prev = btn.textContent;
    btn.textContent = 'Eklendi ✓';
    setTimeout(() => { btn.textContent = prev; }, 1200);
  });

  /* -------------------- Product Detail Modal -------------------- */
  const modal = document.getElementById('partModal');
  if (modal) {
    const pmMedia = document.getElementById('pmMedia');
    const pmCat = document.getElementById('pmCat');
    const pmStock = document.getElementById('pmStock');
    const pmTitle = document.getElementById('pmTitle');
    const pmBrand = document.getElementById('pmBrand');
    const pmOem = document.getElementById('pmOem');
    const pmVehicle = document.getElementById('pmVehicle');
    const pmDesc = document.getElementById('pmDesc');
    const pmQty = document.getElementById('pmQty');
    const pmQtyBox = document.getElementById('pmQtyBox');
    const pmAddBtn = document.getElementById('pmAddBtn');
    const pmWaBtn = document.getElementById('pmWaBtn');
    const pmCopyOem = document.getElementById('pmCopyOem');
    const pmOutNotice = document.getElementById('pmOutNotice');
    let activePart = null;

    const stockCls = s => (s === 'Var' ? 's-ok' : 's-err');

    const openModalFromCard = card => {
      if (!card) return;
      const d = card.dataset;
      activePart = {
        id: d.id,
        name: d.name || '',
        oem: d.oem || '',
        brand: d.brand || '',
        category: d.category || '',
        vehicle: d.vehicle || '',
        stock: d.stock || 'Var',
        image: d.image || '',
        description: d.desc || ''
      };

      pmMedia.replaceChildren();
      if (activePart.image) {
        const img = document.createElement('img');
        img.src = activePart.image;
        img.alt = activePart.name;
        pmMedia.appendChild(img);
      } else {
        const cardPh = card.querySelector('.part-ph');
        if (cardPh) {
          pmMedia.appendChild(cardPh.cloneNode(true));
        }
      }

      pmCat.textContent = activePart.category;
      pmStock.textContent = activePart.stock;
      pmStock.className = `st ${stockCls(activePart.stock)}`;
      pmTitle.textContent = activePart.name;
      pmBrand.textContent = activePart.brand ? `Marka: ${activePart.brand}` : 'Kurumsal Toptan Parça';
      pmOem.textContent = activePart.oem || '-';
      pmCopyOem.hidden = !activePart.oem;
      pmVehicle.textContent = activePart.vehicle || 'Universal / Çoklu Uyum';
      pmDesc.textContent = activePart.description || 'Bu parça için ek teknik açıklama girilmemiş. Detaylı bilgi ve stok/fiyat teyidi için WhatsApp hattımızdan sorabilirsiniz.';
      const inStock = activePart.stock === 'Var';
      pmQty.value = '1';
      if (pmQtyBox) pmQtyBox.hidden = !inStock;
      if (pmAddBtn) pmAddBtn.hidden = !inStock;
      if (pmOutNotice) pmOutNotice.hidden = inStock;

      const waMsg = inStock
        ? `Merhaba, "${activePart.name}"${activePart.oem ? ` (OEM: ${activePart.oem})` : ''} parçası için fiyat ve stok bilgisi almak istiyorum.`
        : `Merhaba, "${activePart.name}"${activePart.oem ? ` (OEM: ${activePart.oem})` : ''} parçası stokta yok görünüyor. Termin ve tedarik süresi hakkında bilgi alabilir miyim?`;
      pmWaBtn.href = `https://wa.me/${window.WA || ''}?text=${encodeURIComponent(waMsg)}`;

      if (!modal.open) modal.showModal();
    };

    const closeModal = () => modal.close();

    document.addEventListener('click', ev => {
      if (ev.target.closest('[data-close-modal]')) {
        closeModal();
        return;
      }
      const trigger = ev.target.closest('.open-detail');
      if (trigger) {
        openModalFromCard(trigger.closest('.card'));
      }
    });

    document.getElementById('pmQtyMinus').onclick = () => {
      pmQty.value = String(Math.max(1, (parseInt(pmQty.value, 10) || 1) - 1));
    };
    document.getElementById('pmQtyPlus').onclick = () => {
      pmQty.value = String(Math.min(999, (parseInt(pmQty.value, 10) || 1) + 1));
    };
    pmAddBtn.onclick = () => {
      if (!activePart || activePart.stock !== 'Var') return;
      addItemToCart(activePart, parseInt(pmQty.value, 10) || 1);
      closeModal();
    };
    pmCopyOem.onclick = async () => {
      if (!activePart?.oem) return;
      try {
        await navigator.clipboard.writeText(activePart.oem);
        showToast(`OEM kodu kopyalandı: ${activePart.oem}`);
      } catch {
        showToast(activePart.oem);
      }
    };
  }

  /* -------------------- Order List Page (/liste) -------------------- */
  const listBox = document.getElementById('list');
  if (listBox) {
    const sumKinds = document.getElementById('sumKinds');
    const sumQty = document.getElementById('sumQty');
    const clearBtn = document.getElementById('clearList');
    const ordForm = document.getElementById('ord');
    const ordErr = document.getElementById('ordErr');
    const ordSubmit = document.getElementById('ordSubmit');
    const orderDone = document.getElementById('orderDone');
    const doneCode = document.getElementById('doneCode');
    const doneWaLink = document.getElementById('doneWaLink');
    const doneResetBtn = document.getElementById('doneResetBtn');

    const updateSummary = list => {
      if (sumKinds) sumKinds.textContent = String(list.length);
      if (sumQty) sumQty.textContent = String(list.reduce((s, i) => s + (Number(i.qty) || 1), 0));
    };

    const drawList = () => {
      const list = getCart();
      updateSummary(list);
      listBox.replaceChildren();

      if (!list.length) {
        const p = document.createElement('p');
        p.className = 'mut';
        p.textContent = 'Sipariş listeniz şu anda boş. ';
        const a = document.createElement('a');
        a.href = '/katalog';
        a.textContent = 'Parça kataloğuna göz atın →';
        a.style.color = 'var(--acc)';
        p.appendChild(a);
        listBox.appendChild(p);
        return;
      }

      list.forEach((item, idx) => {
        const row = document.createElement('div');
        row.className = 'li';

        const info = document.createElement('div');
        info.className = 'li-info';

        const thumb = document.createElement('div');
        thumb.className = 'li-thumb';
        if (item.image) {
          const img = document.createElement('img');
          img.src = item.image;
          img.alt = item.name;
          img.style.width = '100%';
          img.style.height = '100%';
          img.style.objectFit = 'cover';
          img.style.borderRadius = '8px';
          thumb.appendChild(img);
        } else {
          thumb.textContent = 'O19';
        }

        const textWrap = document.createElement('div');
        const title = document.createElement('strong');
        title.textContent = item.name;
        const sub = document.createElement('small');
        sub.textContent = [item.brand, item.oem ? `OEM: ${item.oem}` : ''].filter(Boolean).join(' · ') || 'Stok Kodu Yok';
        textWrap.append(title, sub);
        info.append(thumb, textWrap);

        const qtyWrap = document.createElement('div');
        qtyWrap.className = 'li-qty';

        const stepper = document.createElement('div');
        stepper.className = 'qty-box';
        const minus = document.createElement('button');
        minus.type = 'button';
        minus.textContent = '−';
        const input = document.createElement('input');
        input.type = 'number';
        input.min = '1';
        input.value = String(item.qty || 1);
        const plus = document.createElement('button');
        plus.type = 'button';
        plus.textContent = '+';

        const setQty = next => {
          const val = Math.max(1, parseInt(next, 10) || 1);
          list[idx].qty = val;
          input.value = String(val);
          saveCart(list);
          updateSummary(list);
        };
        minus.onclick = () => setQty((list[idx].qty || 1) - 1);
        plus.onclick = () => setQty((list[idx].qty || 1) + 1);
        input.onchange = () => setQty(input.value);

        stepper.append(minus, input, plus);

        const del = document.createElement('button');
        del.type = 'button';
        del.className = 'lnk';
        del.textContent = 'Kaldır';
        del.onclick = () => {
          list.splice(idx, 1);
          saveCart(list);
          drawList();
        };

        qtyWrap.append(stepper, del);
        row.append(info, qtyWrap);
        listBox.appendChild(row);
      });
    };

    drawList();

    if (clearBtn) {
      clearBtn.onclick = () => {
        if (!getCart().length) return;
        if (confirm('Sipariş listenizdeki tüm parçalar temizlensin mi?')) {
          saveCart([]);
          drawList();
        }
      };
    }

    if (doneResetBtn) {
      doneResetBtn.onclick = () => {
        saveCart([]);
        orderDone.hidden = true;
        ordForm.hidden = false;
        ordForm.reset();
        drawList();
      };
    }

    ordForm.onsubmit = async ev => {
      ev.preventDefault();
      ordErr.hidden = true;
      const items = getCart();
      if (!items.length) {
        ordErr.textContent = 'Önce kataloğumuzdan sipariş listenize parça ekleyin.';
        ordErr.hidden = false;
        return;
      }

      const firm = document.getElementById('firm').value.trim();
      const phone = document.getElementById('phone').value.trim();
      const note = document.getElementById('note').value.trim();

      ordSubmit.disabled = true;
      ordSubmit.textContent = 'Kaydediliyor…';
      const waWin = window.open('', '_blank');

      try {
        const res = await fetch('/api/siparis', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
          body: JSON.stringify({ firm, phone, note, items })
        });
        const data = await res.json();
        if (!res.ok || !data.ok) {
          if (waWin && !waWin.closed) waWin.close();
          ordErr.textContent = data.error || 'Sipariş kaydedilemedi.';
          ordErr.hidden = false;
          return;
        }

        doneCode.textContent = data.orderCode;
        doneWaLink.href = data.waUrl;
        orderDone.hidden = false;
        ordForm.hidden = true;
        saveCart([]);
        drawList();
        showToast(`Sipariş kaydedildi (${data.orderCode})`);

        if (waWin && !waWin.closed) {
          waWin.location.href = data.waUrl;
        }
      } catch {
        if (waWin && !waWin.closed) waWin.close();
        ordErr.textContent = 'Sunucuya bağlanılamadı, lütfen tekrar deneyin.';
        ordErr.hidden = false;
      } finally {
        ordSubmit.disabled = false;
        ordSubmit.textContent = "Siparişi Kaydet ve WhatsApp'tan Gönder";
      }
    };
  }
})();
