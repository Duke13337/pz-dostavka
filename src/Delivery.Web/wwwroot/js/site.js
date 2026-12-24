function revealSection() {
    const section = document.getElementById(location.hash.slice(1));
    if (section?.matches('details')) {
        section.open = true;
        section.scrollIntoView({block: 'start'});
    }
}
window.addEventListener('hashchange', revealSection);
revealSection();

function editOrder(order, endpoint) {
    const url = new URL(endpoint, location.href);
    url.searchParams.set('orderId', order.dataset.id);
    const forms = [...order.querySelectorAll('form')];
    function update(form) {
        const select = form.querySelector('select');
        const option = select.selectedOptions[0];
        const same = option.defaultSelected || (!select.value && !select.querySelector('[selected]'));
        const assign = select.name === 'courierId';
        const button = form.querySelector('button');
        const feedback = form.querySelector('small');
        const reason = option.dataset.reason;
        const remove = assign && !select.value && !same;
        button.textContent = assign ? (remove ? 'Снять курьера' : 'Назначить') : 'Перенести';
        button.disabled = same;
        feedback.classList.toggle('needs', !!reason);
        feedback.textContent = reason ? reason + '. Выберите другой вариант. Если расписание изменилось, можно повторить попытку.' :
            same ? (select.value ? (assign ? 'Сейчас назначен этот курьер.' : 'Текущее время доставки.') : 'Выберите курьера из списка.') :
            remove ? 'После сохранения заказ останется без курьера.' :
            option.dataset.checked ? (assign ? 'Курьер подходит по времени, району и загрузке.' : 'Можно перенести. Назначение курьера сохранится.') :
            'Проверим доступность при сохранении.';
        if (reason) button.textContent = assign ? 'Попробовать назначить' : 'Попробовать перенести';
    }
    for (const form of forms) {
        form.addEventListener('change', () => {
            // Не оставляем неподтверждённый выбор в соседней форме.
            for (const other of forms) {
                if (other !== form) other.reset();
                update(other);
            }
        });
        update(form);
    }
    fetch(url).then(response => {
        if (!response.ok) throw new Error();
        return response.json();
    }).then(groups => {
        for (const form of forms) {
            const select = form.querySelector('select');
            const selected = select.value;
            const reasons = new Map(Object.entries(groups[select.name]));
            const allowed = document.createElement('optgroup');
            const busy = document.createElement('optgroup');
            allowed.label = 'Подходят';
            busy.label = 'Есть ограничения';
            for (const option of [...select.options]) {
                if (!option.value || option.defaultSelected || !reasons.has(option.value)) continue;
                const reason = reasons.get(option.value);
                option.dataset.checked = 'true';
                if (reason) {
                    option.dataset.reason = reason;
                    option.textContent += ' — ' + reason;
                }
                (reason ? busy : allowed).append(option);
            }
            if (allowed.children.length) select.append(allowed);
            if (busy.children.length) select.append(busy);
            select.value = selected;
            update(form);
        }
    }).catch(() => {
        for (const form of forms) form.querySelector('small').textContent = 'Проверим доступность при сохранении.';
    });
}

function ordersList(list) {
    const find = document.getElementById('find');
    const tabs = [...list.querySelectorAll('[data-filter]')];
    const rows = [...list.querySelectorAll('.order')];
    const empty = document.getElementById('noResults');
    const params = new URLSearchParams(location.search);
    let mode = params.get('filter') || 'all';
    if (!tabs.some(tab => tab.dataset.filter === mode)) mode = 'all';
    let prior;
    try {
        if (document.querySelector('[data-result]')) prior = JSON.parse(sessionStorage.getItem('delivery-edit'));
        sessionStorage.removeItem('delivery-edit');
    } catch {}
    if (prior) { mode = prior.mode; find.value = prior.find; }
    function filter() {
        const query = find.value.toLowerCase().trim();
        let count = 0;
        for (const row of rows) {
            row.hidden = (mode !== 'all' && row.dataset.state !== mode) ||
                !row.querySelector('summary').textContent.toLowerCase().includes(query);
            if (!row.hidden) count++;
        }
        for (const tab of tabs) tab.setAttribute('aria-pressed', String(tab.dataset.filter === mode));
        empty.hidden = count > 0;
    }
    for (const row of rows) {
        row.addEventListener('toggle', () => {
            if (!row.open || row.dataset.bound) return;
            row.dataset.bound = 'yes';
            editOrder(row, list.dataset.options);
        });
        row.addEventListener('submit', () => {
            try { sessionStorage.setItem('delivery-edit', JSON.stringify({id:row.dataset.id, mode, find:find.value})); } catch {}
        });
    }
    for (const tab of tabs) tab.onclick = () => { mode = tab.dataset.filter; filter(); };
    find.oninput = filter;
    empty.querySelector('button').onclick = () => { mode='all'; find.value=''; filter(); };
    list.querySelector('.tools').hidden = false;
    filter();
    const edited = rows.find(row => row.dataset.id === prior?.id);
    if (edited && !edited.hidden) {
        if (document.querySelector('[data-result][role="alert"]')) edited.open = true;
        edited.after(document.querySelector('[data-result]'));
        edited.scrollIntoView({block:'center'});
    }
}
const list = document.getElementById('orders');
if (list) ordersList(list);

for (const form of document.querySelectorAll('form[data-access]')) {
    const role = form.elements.role;
    const buyer = form.elements.clientName;
    function showBuyer() {
        buyer.disabled = role.value !== 'Client';
        buyer.closest('label').hidden = buyer.disabled;
    }
    role.onchange = showBuyer;
    showBuyer();
}
for (const form of document.querySelectorAll('form[data-replace]')) {
    form.onsubmit = () => confirm('Заменить заказы, курьеров и интервалы данными из файла? Ручные назначения могут исчезнуть.');
}

// Подписи для вертикального представления таблиц на узких экранах.
for (const table of document.querySelectorAll('table.table')) {
    const headers = [...table.querySelectorAll('thead th')].map(h => h.textContent.trim());
    for (const row of table.querySelectorAll('tbody tr, tfoot tr')) {
        [...row.cells].forEach((cell,i) => cell.dataset.title = headers[i] || '');
    }
}
