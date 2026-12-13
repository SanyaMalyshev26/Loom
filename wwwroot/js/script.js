// Корзина, выбор цвета, размера и количества товара.
const maxQuantityPerOrderLine = 99;

function readCart() {
    try {
        const saved = JSON.parse(localStorage.getItem('cart') || '[]');
        if (!Array.isArray(saved)) return [];

        return saved.filter(item => item &&
            Number.isInteger(Number(item.variantId)) && Number(item.variantId) > 0 &&
            Number.isInteger(Number(item.qty)) && Number(item.qty) > 0 &&
            Number.isFinite(Number(item.price)) && Number(item.price) >= 0)
            .map(item => ({
                ...item,
                variantId: Number(item.variantId),
                qty: Math.min(maxQuantityPerOrderLine, Number(item.qty)),
                price: Number(item.price),
                stock: Math.max(Number(item.qty), Number(item.stock) || 0)
            }));
    } catch {
        return [];
    }
}

window.cart = readCart();

function normalizeColor(value) {
    return String(value ?? '')
        .trim()
        .toLowerCase()
        .replace(/ё/g, 'е');
}
function illustrationColorClass(color) {
    const normalized = normalizeColor(color);
    if (normalized.includes('бел')) return 'garment-color-white';
    if (normalized.includes('черн')) return 'garment-color-black';
    if (normalized.includes('син')) return 'garment-color-blue';
    if (normalized.includes('сер')) return 'garment-color-gray';
    return 'garment-color-beige';
}
function updateIllustration(card, color) {
    const image = card.querySelector('.product-illustration');
    if (!image) return;
    image.classList.remove('garment-color-white', 'garment-color-black', 'garment-color-blue', 'garment-color-gray', 'garment-color-beige');
    image.classList.add(illustrationColorClass(color));
}

function illustrationColorClass(color) {
    const normalized = normalizeColor(color);
    if (normalized.includes('бел')) return 'garment-color-white';
    if (normalized.includes('черн')) return 'garment-color-black';
    if (normalized.includes('син')) return 'garment-color-blue';
    if (normalized.includes('сер')) return 'garment-color-gray';
    return 'garment-color-beige';
}

function updateIllustration(card, color) {
    const image = card.querySelector('.product-illustration');
    if (!image) return;
    image.classList.remove('garment-color-white', 'garment-color-black', 'garment-color-blue', 'garment-color-gray', 'garment-color-beige');
    image.classList.add(illustrationColorClass(color));
}

function updateCartBadge() {
    const badge = document.getElementById('cart-count');
    if (!badge) return;
    badge.textContent = window.cart.reduce((sum, item) => sum + Number(item.qty || 0), 0);
}

function animateCartAddition(card) {
    const target = document.querySelector('.store-cart');
    if (!target || !card) return;
    const source = card.querySelector('.product-illustration, .product-image img, .product-artwork img');
    const start = source?.getBoundingClientRect() ?? card.getBoundingClientRect();
    const end = target.getBoundingClientRect();
    const flight = source?.cloneNode(true) ?? document.createElement('div');
    flight.classList.add('cart-flight');
    Object.assign(flight.style, { left: `${start.left}px`, top: `${start.top}px`, transform: 'scale(1)', opacity: '1' });
    document.body.appendChild(flight);
    requestAnimationFrame(() => {
        Object.assign(flight.style, { left: `${end.left + end.width / 2 - 36}px`, top: `${end.top + end.height / 2 - 36}px`, transform: 'scale(.2)', opacity: '0' });
    });
    flight.addEventListener('transitionend', () => flight.remove(), { once: true });
    target.classList.remove('cart-bump');
    void target.offsetWidth;
    target.classList.add('cart-bump');
}

function markSelectedColor(card, color) {
    card.dataset.selectedColor = color;
    updateIllustration(card, color);
    card.querySelectorAll('.color-swatch').forEach(swatch => {
        const selected = normalizeColor(swatch.dataset.color) === normalizeColor(color);
        swatch.classList.toggle('selected', selected);
        swatch.setAttribute('aria-pressed', String(selected));
    });
}

function syncVariant(card) {
    const color = normalizeColor(card.dataset.selectedColor);
    const size = (card.querySelector('.size-select')?.value || '').trim().toUpperCase();
    const variantSelect = card.querySelector('.variant-select');
    const button = card.querySelector('.add-to-cart');
    const qtyInput = card.querySelector('.qty-input');
    const status = card.querySelector('.variant-status');
    if (!variantSelect || !button) return;

    const match = [...variantSelect.options].find(option =>
        option.value &&
        normalizeColor(option.dataset.color) === color &&
        (option.dataset.size || '').trim().toUpperCase() === size &&
        !option.disabled &&
        Number(option.dataset.stock) > 0);

    variantSelect.value = match ? match.value : '';
    button.disabled = !match;
    if (status) {
        status.textContent = match ? `В наличии: ${match.dataset.stock} шт.` :
            (color && size ? 'Нет в наличии в выбранном размере и цвете.' :
                ([...variantSelect.options].some(option => option.value && !option.disabled)
                    ? '' : 'Товар пока недоступен для заказа.'));
    }

    if (qtyInput) {
        const maxStock = match ? Math.min(Number(match.dataset.stock), maxQuantityPerOrderLine) : 1;
        qtyInput.max = String(maxStock);
        if (Number(qtyInput.value) > maxStock) {
            qtyInput.value = String(maxStock);
        }
    }
}

document.querySelectorAll('.product-card').forEach(card => {
    const firstSwatch = card.querySelector('.color-swatch');
    if (firstSwatch) markSelectedColor(card, firstSwatch.dataset.color);
    card.querySelectorAll('.color-swatch').forEach(swatch => {
        swatch.addEventListener('click', () => {
            markSelectedColor(card, swatch.dataset.color);
            syncVariant(card);
        });
    });

    const sizeSelect = card.querySelector('.size-select');
    const variantSelect = card.querySelector('.variant-select');
    sizeSelect?.addEventListener('change', () => syncVariant(card));
    variantSelect?.addEventListener('change', () => {
        const variant = variantSelect.selectedOptions[0];
        if (!variant?.value || !sizeSelect) return;

        const size = [...sizeSelect.options].find(option =>
            option.value.toUpperCase() === variant.dataset.size?.toUpperCase());
        if (!size) return;

        sizeSelect.value = size.value;
        markSelectedColor(card, variant.dataset.color);
        syncVariant(card);
    });
    syncVariant(card);

    const qtyInput = card.querySelector('.qty-input');
    const qtyMinus = card.querySelector('.qty-minus');
    const qtyPlus = card.querySelector('.qty-plus');

    if (qtyInput && qtyMinus && qtyPlus) {
        qtyMinus.addEventListener('click', () => {
            const current = Math.max(1, Number(qtyInput.value) || 1);
            qtyInput.value = String(Math.max(1, current - 1));
        });
        qtyPlus.addEventListener('click', () => {
            const current = Math.max(1, Number(qtyInput.value) || 1);
            const max = Number(qtyInput.max) || 1;
            qtyInput.value = String(Math.min(max, current + 1));
        });
    }
});

document.querySelectorAll('.forecast-comparison').forEach(table => {
    const marker = table.closest('.comparison-table-wrap')?.querySelector('.comparison-marker');
    table.addEventListener('pointerover', event => {
        const cell = event.target.closest('th, td');
        if (!cell || !table.contains(cell)) return;
        const column = cell.cellIndex;
        table.style.setProperty('--comparison-column', String(column));
        marker?.style.setProperty('--comparison-column', String(column));
        table.querySelectorAll('.comparison-hover').forEach(item => item.classList.remove('comparison-hover'));
        table.querySelectorAll(`tr > :nth-child(${column + 1})`).forEach(item => item.classList.add('comparison-hover'));
        marker?.classList.add('is-visible');
    });
    table.addEventListener('pointerleave', () => {
        table.querySelectorAll('.comparison-hover').forEach(item => item.classList.remove('comparison-hover'));
        marker?.classList.remove('is-visible');
    });
});

document.querySelectorAll('.forecast-chart').forEach(chart => {
    const marker = chart.querySelector('.forecast-chart-marker');
    const tooltip = chart.querySelector('.forecast-tooltip');
    chart.querySelectorAll('.forecast-bar').forEach(bar => {
        bar.addEventListener('pointerenter', () => {
            chart.querySelectorAll('.forecast-bar-active').forEach(item => item.classList.remove('forecast-bar-active'));
            bar.classList.add('forecast-bar-active');
            const chartBox = chart.getBoundingClientRect();
            const barBox = bar.getBoundingClientRect();
            if (marker) {
                marker.style.left = `${barBox.left - chartBox.left + barBox.width / 2}px`;
                marker.classList.add('is-visible');
            }
            if (tooltip) {
                tooltip.textContent = `${bar.dataset.date} · ${bar.dataset.value}`;
                tooltip.style.left = `${barBox.left - chartBox.left + barBox.width / 2}px`;
                tooltip.classList.add('is-visible');
            }
        });
    });
    chart.addEventListener('pointerleave', () => {
        chart.querySelectorAll('.forecast-bar-active').forEach(item => item.classList.remove('forecast-bar-active'));
        marker?.classList.remove('is-visible');
        tooltip?.classList.remove('is-visible');
    });
});

document.querySelectorAll('.add-to-cart').forEach(button => {
    const originalText = button.textContent;
    let feedbackTimer;
    button.addEventListener('click', () => {
        const card = button.closest('.product-card');
        const select = card?.querySelector('.variant-select');
        const option = select?.selectedOptions[0];
        const variantId = Number(select?.value);
        const stock = Number(option?.dataset.stock);
        const price = Number(button.dataset.price);
        const qtyInput = card?.querySelector('.qty-input');
        const requestedQty = Math.max(1, Number(qtyInput?.value) || 1);

        if (!variantId || !Number.isInteger(stock) || stock < 1 || !Number.isFinite(price)) return;

        const existing = window.cart.find(item => Number(item.variantId) === variantId);
        const maxQuantity = Math.min(stock, maxQuantityPerOrderLine);
        if ((existing?.qty || 0) + requestedQty > maxQuantity) {
            alert(`Можно заказать не больше ${maxQuantity} шт. этого варианта.`);
            return;
        }

        if (existing) {
            existing.qty += requestedQty;
            existing.stock = stock;
        } else {
            window.cart.push({
                variantId,
                name: button.dataset.name,
                size: option.dataset.size,
                color: option.dataset.color,
                price,
                qty: requestedQty,
                stock
            });
        }
        localStorage.setItem('cart', JSON.stringify(window.cart));
        updateCartBadge();
        animateCartAddition(card);
        button.textContent = '✓ Добавлено';
        clearTimeout(feedbackTimer);
        feedbackTimer = setTimeout(() => button.textContent = originalText, 800);
    });
});
updateCartBadge();
