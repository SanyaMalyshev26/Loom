// Корзина, выбор цвета, размера и количества товара.
window.cart = JSON.parse(localStorage.getItem('cart') || '[]')
    .filter(item => Number.isInteger(Number(item.variantId)) && Number(item.qty) > 0);
localStorage.setItem('cart', JSON.stringify(window.cart));

function normalizeColor(value) {
    return String(value ?? '')
        .trim()
        .toLowerCase()
        .replace(/ё/g, 'е');
}

function updateCartBadge() {
    const badge = document.getElementById('cart-count');
    if (!badge) return;
    badge.textContent = window.cart.reduce((sum, item) => sum + Number(item.qty || 0), 0);
}

function syncVariant(card) {
    const color = normalizeColor(card.dataset.selectedColor);
    const size = (card.querySelector('.size-select')?.value || '').trim().toUpperCase();
    const variantSelect = card.querySelector('.variant-select');
    const button = card.querySelector('.add-to-cart');
    const qtyInput = card.querySelector('.qty-input');
    if (!variantSelect || !button) return;

    const match = [...variantSelect.options].find(option =>
        option.value &&
        normalizeColor(option.dataset.color) === color &&
        (option.dataset.size || '').trim().toUpperCase() === size &&
        !option.disabled &&
        Number(option.dataset.stock) > 0);

    variantSelect.value = match ? match.value : '';
    button.disabled = !match;

    if (qtyInput && match) {
        const maxStock = Number(match.dataset.stock) || 1;
        qtyInput.max = String(maxStock);
        if (Number(qtyInput.value) > maxStock) {
            qtyInput.value = String(maxStock);
        }
    }
}

document.querySelectorAll('.product-card').forEach(card => {
    card.querySelectorAll('.color-swatch').forEach(swatch => {
        swatch.addEventListener('click', () => {
            card.dataset.selectedColor = swatch.dataset.color;
            card.querySelectorAll('.color-swatch').forEach(item =>
                item.classList.toggle('selected', item === swatch));
            syncVariant(card);
        });
    });

    card.querySelector('.size-select')?.addEventListener('change', () => syncVariant(card));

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
            const max = Number(qtyInput.max) || 99;
            qtyInput.value = String(Math.min(max, current + 1));
        });
    }
});

document.querySelectorAll('.add-to-cart').forEach(button => {
    button.addEventListener('click', () => {
        const card = button.closest('.product-card');
        const select = card?.querySelector('.variant-select');
        const option = select?.selectedOptions[0];
        const variantId = Number(select?.value);
        const stock = Number(option?.dataset.stock);
        const qtyInput = card?.querySelector('.qty-input');
        const requestedQty = Math.max(1, Number(qtyInput?.value) || 1);

        if (!variantId || stock < 1) return;

        const existing = window.cart.find(item => Number(item.variantId) === variantId);
        if (existing) {
            if (existing.qty + requestedQty > stock) {
                alert(`Доступно максимум ${stock} шт. этого варианта.`);
                return;
            }
            existing.qty += requestedQty;
            existing.stock = stock;
        } else {
            if (requestedQty > stock) {
                alert(`Доступно максимум ${stock} шт. этого варианта.`);
                return;
            }
            window.cart.push({
                variantId,
                name: button.dataset.name,
                size: option.dataset.size,
                color: option.dataset.color,
                price:

(button.dataset.price),
                qty: requestedQty,
                stock
            });
        }
        localStorage.setItem('cart', JSON.stringify(window.cart));
        updateCartBadge();
        const originalText = button.textContent;
        button.textContent = '✓ Добавлено';
        setTimeout(() => button.textContent = originalText, 800);
    });
});
updateCartBadge(); parseFloat