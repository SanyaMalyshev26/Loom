// script.js загружает корзину из localStorage на всех страницах.
const tbody = document.getElementById('cartTableBody');
const emptyBlock = document.getElementById('emptyCart');
const contentBlock = document.getElementById('cartContent');
const checkoutButton = document.getElementById('checkoutBtn');
const checkoutError = document.getElementById('checkoutError');
const addressSelect = document.getElementById('deliveryAddressId');
const currencyContainer = document.querySelector('[data-currency-code]');
const currencyFormatter = new Intl.NumberFormat(currencyContainer.dataset.currencyCulture, {
    style: 'currency',
    currency: currencyContainer.dataset.currencyCode
});
const checkoutRequestStorageKey = 'loomPendingCheckout';
let checkoutPending = false;

// Сохранение и обновление счётчика в шапке
function saveCart() {
    localStorage.setItem('cart', JSON.stringify(window.cart));
    updateCartBadge(); // функция из script.js
}

// Форматирование цены
function formatPrice(value) {
    return currencyFormatter.format(value);
}

// Рендер всей корзины
function renderCart() {
    if (window.cart.length === 0) {
        emptyBlock.classList.remove('d-none');
        contentBlock.classList.add('d-none');
        return;
    }
    emptyBlock.classList.add('d-none');
    contentBlock.classList.remove('d-none');

    tbody.innerHTML = '';

    window.cart.forEach((item, index) => {
        const row = document.createElement('tr');

        row.innerHTML = `
            <td>
                <div class="d-flex align-items-center gap-3">
                    <img src="https://placehold.co/60x60" alt="" width="60" height="60" class="rounded">
                    <span class="fw-semibold">${escapeHtml(item.name)}<br>
                        <small class="text-muted">${escapeHtml(item.size)} · ${escapeHtml(item.color)}</small>
                    </span>
                </div>
            </td>
            <td class="text-center">
                <div class="input-group input-group-sm justify-content-center" style="max-width:120px; margin:auto;">
                    <button class="btn btn-outline-secondary btn-minus" data-index="${index}">−</button>
                    <span class="cart-quantity" aria-label="Количество: ${item.qty}">${item.qty}</span>
                    <button class="btn btn-outline-secondary btn-plus" data-index="${index}"
                            ${item.qty >= Math.min(item.stock, 99) ? 'disabled' : ''}>+</button>
                </div>
            </td>
            <td class="text-end">${formatPrice(item.price)}</td>
            <td class="text-end fw-semibold">${formatPrice(item.price * item.qty)}</td>
            <td class="text-end">
                <button class="btn btn-sm btn-outline-danger btn-remove" data-index="${index}">✕</button>
            </td>
        `;

        tbody.appendChild(row);
    });

    attachRowEvents();
    updateTotals();
}

function escapeHtml(value) {
    return String(value ?? '').replace(/[&<>"']/g, character => ({
        '&': '&amp;',
        '<': '&lt;',
        '>': '&gt;',
        '"': '&quot;',
        "'": '&#39;'
    })[character]);
}

// Обработчики кнопок +/− и удаления
function attachRowEvents() {
    document.querySelectorAll('.btn-plus').forEach(btn => {
        btn.addEventListener('click', () => {
            const i = parseInt(btn.dataset.index);
            if (window.cart[i].qty >= Math.min(window.cart[i].stock, 99)) return;
            window.cart[i].qty++;
            saveCart();
            renderCart();
        });
    });

    document.querySelectorAll('.btn-minus').forEach(btn => {
        btn.addEventListener('click', () => {
            const i = parseInt(btn.dataset.index);
            if (window.cart[i].qty > 1) {
                window.cart[i].qty--;
            } else {
                window.cart.splice(i, 1);
            }
            saveCart();
            renderCart();
        });
    });

    document.querySelectorAll('.btn-remove').forEach(btn => {
        btn.addEventListener('click', () => {
            const i = parseInt(btn.dataset.index);
            window.cart.splice(i, 1);
            saveCart();
            renderCart();
        });
    });
}

// Подсчёт итогов
function updateTotals() {
    const totalItems = window.cart.reduce((sum, i) => sum + Number(i.qty), 0);
    const subtotal = window.cart.reduce((sum, i) => sum + i.price * i.qty, 0);

    document.getElementById('totalItems').textContent = totalItems;
    document.getElementById('subtotal').textContent = formatPrice(subtotal);
    document.getElementById('grandTotal').textContent = formatPrice(subtotal);
}

function getStoredObject(key) {
    try {
        return JSON.parse(sessionStorage.getItem(key));
    } catch {
        return null;
    }
}

function idempotencyKeyFor(body) {
    const previous = getStoredObject(checkoutRequestStorageKey);
    if (previous?.body === body && typeof previous.key === 'string') return previous.key;

    const key = Array.from(crypto.getRandomValues(new Uint8Array(16)),
        byte => byte.toString(16).padStart(2, '0')).join('');
    sessionStorage.setItem(checkoutRequestStorageKey, JSON.stringify({ body, key }));
    return key;
}

function showCheckoutError(message) {
    checkoutError.textContent = message;
    checkoutError.classList.toggle('d-none', !message);
}

checkoutButton.addEventListener('click', async () => {
    if (checkoutPending || window.cart.length === 0) return;

    const lines = window.cart.map(item => ({ variantId: Number(item.variantId), qty: Number(item.qty) }));
    lines.sort((first, second) => first.variantId - second.variantId);
    const body = JSON.stringify({ addressId: Number(addressSelect?.value ?? 0), lines });
    const token = document.querySelector('input[name="__RequestVerificationToken"]').value;
    const controls = [checkoutButton, addressSelect, ...tbody.querySelectorAll('button')]
        .filter(control => control && !control.disabled);
    checkoutPending = true;
    controls.forEach(control => { control.disabled = true; });
    showCheckoutError('');

    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 30000);
    let navigating = false;
    try {
        const response = await fetch('/Orders/Create', {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json',
                'RequestVerificationToken': token,
                'Idempotency-Key': idempotencyKeyFor(body)
            },
            body,
            signal: controller.signal
        });

        if (response.status === 401) {
            navigating = true;
            window.location.href = '/Account/Login?returnUrl=%2FCart';
            return;
        }

        const result = await response.json().catch(() => null);
        if (!response.ok || !Number.isInteger(result?.orderId)) {
            showCheckoutError(result?.message || 'Не удалось оформить заказ. Проверьте данные и попробуйте снова.');
            return;
        }

        sessionStorage.setItem('loomCheckoutNotice', JSON.stringify({ orderId: result.orderId }));
        window.cart = [];
        saveCart();
        sessionStorage.removeItem(checkoutRequestStorageKey);
        navigating = true;
        window.location.reload();
    } catch {
        showCheckoutError('Связь с магазином прервалась. Попробуйте оформить заказ ещё раз.');
    } finally {
        clearTimeout(timeout);
        if (!navigating) {
            checkoutPending = false;
            controls.forEach(control => { control.disabled = false; });
        }
    }
});

// Старт
const checkoutNotice = getStoredObject('loomCheckoutNotice');
if (Number.isInteger(checkoutNotice?.orderId)) {
    document.getElementById('checkoutNotice').classList.remove('d-none');
    document.getElementById('checkoutNoticeOrder').textContent = `Заказ №${checkoutNotice.orderId}`;
}
sessionStorage.removeItem('loomCheckoutNotice');
renderCart();
