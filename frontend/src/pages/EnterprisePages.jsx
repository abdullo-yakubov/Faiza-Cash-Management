import React, {useState} from 'react';
import {api} from '../services/api.js';
import {money, dateText, monthStart, today} from '../utils/format.js';
import {DataView, useResource, Tabs, Badge, quantity} from '../components/DataView.jsx';
import {t} from '../i18n/index.js';

// Разделы V10 поверх готовых API других агентов: склад и торговля — /api/distribution (Agent 03),
// банки и бюджеты — /api/finance (Agent 02). Только чтение: права на запись проверяет сервер,
// а формы создания документов добавляются вместе с согласованными сценариями.

const active = row => row.active === false ? <Badge tone="muted">{t('Отключён')}</Badge> : <Badge tone="ok">{t('Активен')}</Badge>;
const stockDocKinds = {receipt: t('Приёмка'), transfer: t('Перемещение'), writeoff: t('Списание'), count: t('Инвентаризация'), state_change: t('Смена состояния')};
const docStatus = {
  draft: [t('Черновик'), 'muted'], posted: [t('Проведён'), 'ok'], in_transit: [t('В пути'), 'info'], received: [t('Получен'), 'ok'],
  cancelled: [t('Отменён'), 'muted'], reversed: [t('Сторнирован'), 'warn'], ordered: [t('Заказан'), 'info'], partial: [t('Частично получен'), 'warn'], closed: [t('Закрыт'), 'muted']
};
const status = value => { const [label, tone] = docStatus[value] || [value, 'neutral']; return <Badge tone={tone}>{label}</Badge>; };
const units = {pcs: t('шт.'), kg: t('кг'), l: t('л'), m: t('м'), pack: t('уп.')};
const unit = code => units[code] || code || '—';
const stockStates = {available: t('Доступен'), quarantine: t('Карантин'), blocked: t('Заблокирован')};

export function SalesPage({currency = 'TJS'}) {
  const [page, setPage] = useState(1);
  const [response, retry] = useResource('sales:' + page, signal => api('/distribution/sales-orders?page=' + page, {signal}));
  const {items, total, pageSize} = response.data || {};
  return <DataView state={{...response, data: items}} onRetry={retry} title={t('Продажи')}
    toolbar={<div className="pagination">
      <button type="button" disabled={page === 1} onClick={() => setPage(page - 1)}>{t('Предыдущая страница')}</button>
      <span>{t('Страница')} {page}</span>
      <button type="button" disabled={!(page * pageSize < total)} onClick={() => setPage(page + 1)}>{t('Следующая страница')}</button>
    </div>}
    columns={[
      {key: 'number', label: t('Номер')},
      {key: 'orderDate', label: t('Дата'), render: row => dateText(row.orderDate)},
      {key: 'totalAmount', label: t('Сумма'), numeric: true, render: row => money(row.totalAmount) + ' ' + currency},
      {key: 'status', label: t('Состояние'), render: row => status(row.status)}
    ]}/>;
}

export function LogisticsPage() {
  const [state, retry] = useResource('delivery-trips', async signal =>
    (await api('/distribution/trips', {signal})).map(({trip, ...stats}) => ({...trip, ...stats})));
  return <DataView state={state} onRetry={retry} title={t('Логистика')}
    columns={[
      {key: 'number', label: t('Номер')},
      {key: 'route', label: t('Маршрут')},
      {key: 'date', label: t('Дата'), render: row => dateText(row.date)},
      {key: 'shipments', label: t('Доставки'), numeric: true, render: row => row.delivered + ' / ' + row.shipments},
      {key: 'status', label: t('Состояние'), render: row => status(row.status)}
    ]}/>;
}

export function MarketingPage({currency = 'TJS'}) {
  const [state, retry] = useResource('marketing-campaigns', async signal =>
    (await api('/distribution/campaigns', {signal})).map(({campaign, ...stats}) => ({...campaign, ...stats})));
  return <DataView state={state} onRetry={retry} title={t('Маркетинг')}
    columns={[
      {key: 'name', label: t('Название')},
      {key: 'startDate', label: t('Период'), render: row => dateText(row.startDate) + ' — ' + dateText(row.endDate)},
      {key: 'budget', label: t('Бюджет'), numeric: true, render: row => money(row.budget) + ' ' + currency},
      {key: 'spent', label: t('Расходы'), numeric: true, render: row => money(row.spent) + ' ' + currency},
      {key: 'status', label: t('Состояние'), render: row => status(row.status)}
    ]}/>;
}

export function ProductsPage() {
  const [state, retry] = useResource('products', signal => api('/distribution/products', {signal}));
  return <DataView state={state} onRetry={retry} title={t('Каталог товаров')} hint={t('Карточки товаров с брендом, категорией и условиями хранения.')}
    empty={t('Товаров пока нет. Карточки создаёт менеджер или администратор.')} searchPlaceholder={t('Артикул, название или штрихкод')}
    columns={[
      {key: 'sku', label: t('Артикул')},
      {key: 'name', label: t('Товар'), render: r => <strong>{r.name}</strong>},
      {key: 'brand', label: t('Бренд')},
      {key: 'category', label: t('Категория')},
      {key: 'baseUnit', label: t('Ед.'), render: r => unit(r.baseUnit), search: r => unit(r.baseUnit)},
      {key: 'minStock', label: t('Мин. запас'), numeric: true, render: r => quantity(r.minStock)},
      {key: 'barcode', label: t('Штрихкод')},
      {key: 'active', label: t('Состояние'), render: active, search: () => ''}
    ]}/>;
}

export function StockPage() {
  const [tab, setTab] = useState('balances');
  const [warehouses] = useResource('warehouses', signal => api('/distribution/warehouses', {signal}));
  const list = Array.isArray(warehouses.data) ? warehouses.data : [];
  const [warehouseId, setWarehouseId] = useState('');
  const chosen = warehouseId || (list[0] ? String(list[0].id) : '');
  const name = id => list.find(w => w.id === id)?.name || '№' + id;
  const [balances, retryBalances] = useResource('stock', signal => api('/distribution/stock', {signal}));
  const [lots, retryLots] = useResource('lots:' + chosen + ':' + tab, signal => tab !== 'lots' ? Promise.resolve([]) : chosen ? api('/distribution/stock/lots?warehouseId=' + chosen, {signal}) : Promise.resolve([]));
  const below = Array.isArray(balances.data) ? balances.data.filter(r => r.belowMinimum).length : null;
  const picker = tab === 'lots' && list.length > 0 && <label className="fz-inline-select"><span>{t('Склад')}</span>
    <select value={chosen} onChange={e => setWarehouseId(e.target.value)}>{list.map(w => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select></label>;
  return <>
    <Tabs label={t('Остатки и партии')} value={tab} onChange={setTab} tabs={[['balances', t('Остатки')], ['lots', t('Партии и сроки годности')]]}/>
    {tab === 'balances' ? <DataView state={balances} onRetry={retryBalances} title={t('Остатки по складам')}
      hint={below ? t('Ниже минимального запаса:') + ' ' + below : t('Доступно = на складе − резерв. В пути — перемещения, ещё не принятые складом.')}
      empty={t('Остатков нет. Они появятся после проведения приёмки.')} rowKey={r => r.warehouseId + ':' + r.productId}
      columns={[
        {key: 'product', label: t('Товар'), render: r => <><strong>{r.product}</strong><small className="fz-sub">{r.sku}</small></>, search: r => r.product + ' ' + r.sku},
        {key: 'warehouseId', label: t('Склад'), render: r => name(r.warehouseId), search: r => name(r.warehouseId)},
        {key: 'onHand', label: t('На складе'), numeric: true, render: r => quantity(r.onHand) + ' ' + unit(r.unit)},
        {key: 'reserved', label: t('Резерв'), numeric: true, render: r => quantity(r.reserved)},
        {key: 'available', label: t('Доступно'), numeric: true, render: r => <strong className={r.belowMinimum ? 'fz-negative' : ''}>{quantity(r.available)}</strong>},
        {key: 'inTransit', label: t('В пути'), numeric: true, render: r => quantity(r.inTransit)},
        {key: 'belowMinimum', label: t('Запас'), render: r => r.belowMinimum ? <Badge tone="danger">{t('Ниже минимума')}</Badge> : <Badge tone="ok">{t('Норма')}</Badge>, search: () => ''}
      ]}/> :
      <DataView state={chosen ? lots : {status: 'success', data: []}} onRetry={retryLots} title={t('Партии на складе')} toolbar={picker}
        hint={t('Партии отсортированы по сроку годности: первой отгружается партия с ближайшим сроком.')}
        empty={list.length ? t('На выбранном складе партий нет.') : t('Складов нет. Сначала администратор создаёт склад филиала.')} rowKey={r => r.balanceId}
        columns={[
          {key: 'product', label: t('Товар'), render: r => <strong>{r.product}</strong>},
          {key: 'lotNumber', label: t('Партия')},
          {key: 'expiryDate', label: t('Годен до'), render: r => r.expiryDate ? dateText(r.expiryDate) : '—'},
          {key: 'location', label: t('Ячейка'), render: r => r.zone + ' / ' + r.location},
          {key: 'state', label: t('Состояние'), render: r => stockStates[r.state] || r.state},
          {key: 'onHand', label: t('На складе'), numeric: true, render: r => quantity(r.onHand)},
          {key: 'available', label: t('Доступно'), numeric: true, render: r => quantity(r.available)}
        ]}/>}
  </>;
}

export function StockDocumentsPage() {
  const [kind, setKind] = useState('');
  const [state, retry] = useResource('stockdocs:' + kind, signal => api('/distribution/stock-documents' + (kind ? '?kind=' + kind : ''), {signal}));
  return <>
    <Tabs label={t('Вид документа')} value={kind} onChange={setKind} tabs={[['', t('Все')], ...Object.entries(stockDocKinds)]}/>
    <DataView state={state} onRetry={retry} title={t('Складские документы')} hint={t('Приёмка, перемещение, списание и инвентаризация. Проведённый документ исправляется сторно.')}
      empty={t('Документов этого вида нет.')} searchPlaceholder={t('Номер или основание')}
      columns={[
        {key: 'number', label: t('Номер'), render: r => <strong>{r.number}</strong>},
        {key: 'date', label: t('Дата'), render: r => dateText(r.date)},
        {key: 'kind', label: t('Вид'), render: r => stockDocKinds[r.kind] || r.kind, search: r => stockDocKinds[r.kind] || r.kind},
        {key: 'status', label: t('Состояние'), render: r => status(r.status), search: r => docStatus[r.status]?.[0] || r.status},
        {key: 'lines', label: t('Строк'), numeric: true},
        {key: 'reason', label: t('Основание')}
      ]}/>
  </>;
}

export function WarehousesPage() {
  const [state, retry] = useResource('warehouses', signal => api('/distribution/warehouses', {signal}));
  return <DataView state={state} onRetry={retry} title={t('Склады филиалов')} hint={t('Сотрудник видит склады филиалов, к кассам которых у него есть доступ.')}
    empty={t('Складов нет. Сначала администратор создаёт склад филиала.')}
    columns={[
      {key: 'code', label: t('Код'), render: r => <strong>{r.code}</strong>},
      {key: 'name', label: t('Название')},
      {key: 'branch', label: t('Филиал')},
      {key: 'active', label: t('Состояние'), render: active, search: () => ''}
    ]}/>;
}

export function CatalogPage() {
  const [tab, setTab] = useState('brands');
  const [brands, retryBrands] = useResource('brands', signal => api('/distribution/brands', {signal}));
  const [makers, retryMakers] = useResource('manufacturers', signal => api('/distribution/manufacturers', {signal}));
  const count = s => Array.isArray(s.data) ? s.data.length : null;
  return <>
    <Tabs label={t('Бренды и производители')} value={tab} onChange={setTab} tabs={[['brands', t('Бренды'), count(brands)], ['makers', t('Производители'), count(makers)]]}/>
    {tab === 'brands' ? <DataView state={brands} onRetry={retryBrands} title={t('Бренды')} empty={t('Брендов пока нет.')}
      columns={[{key: 'name', label: t('Бренд'), render: r => <strong>{r.name}</strong>}, {key: 'manufacturer', label: t('Производитель')}, {key: 'active', label: t('Состояние'), render: active, search: () => ''}]}/> :
      <DataView state={makers} onRetry={retryMakers} title={t('Производители')} empty={t('Производителей пока нет.')}
        columns={[{key: 'name', label: t('Производитель'), render: r => <strong>{r.name}</strong>}, {key: 'country', label: t('Страна')}, {key: 'active', label: t('Состояние'), render: active, search: () => ''}]}/>}
  </>;
}

export function PurchasesPage({currency = 'TJS'}) {
  const [state, retry] = useResource('purchases', signal => api('/distribution/purchase-orders', {signal}));
  // Сумма заказа: BigInt по копейкам, чтобы не терять точность decimal-строк.
  const total = order => {
    let cents = 0n;
    for (const line of order.lines || []) {
      const [w = '0', f = ''] = String(line.unitPrice ?? '0').split('.');
      const price = BigInt(w) * 100n + BigInt((f + '00').slice(0, 2));
      const [qw = '0', qf = ''] = String(line.orderedQuantity ?? '0').split('.');
      cents += price * (BigInt(qw) * 1000n + BigInt((qf + '000').slice(0, 3))) / 1000n;
    }
    const sign = cents < 0n ? '-' : '', abs = cents < 0n ? -cents : cents;
    return sign + (abs / 100n) + '.' + String(abs % 100n).padStart(2, '0');
  };
  return <DataView state={state} onRetry={retry} title={t('Заказы поставщикам')} hint={t('Приёмка по заказу создаёт складской документ и обновляет полученное количество.')}
    empty={t('Заказов поставщикам пока нет.')} searchPlaceholder={t('Номер заказа или поставщик')}
    columns={[
      {key: 'number', label: t('Номер'), render: r => <strong>{r.number}</strong>},
      {key: 'supplier', label: t('Поставщик')},
      {key: 'orderDate', label: t('Дата заказа'), render: r => dateText(r.orderDate)},
      {key: 'expectedDate', label: t('Ожидается'), render: r => r.expectedDate ? dateText(r.expectedDate) : '—'},
      {key: 'status', label: t('Состояние'), render: r => status(r.status), search: r => docStatus[r.status]?.[0] || r.status},
      {key: 'lines', label: t('Позиций'), numeric: true, render: r => r.lines?.length ?? 0, search: () => ''},
      {key: 'total', label: t('Сумма'), numeric: true, render: r => money(total(r)) + ' ' + currency, search: () => ''}
    ]}/>;
}

export function BanksPage() {
  const [state, retry] = useResource('bank-accounts', signal => api('/finance/bank-accounts', {signal}));
  return <DataView state={state} onRetry={retry} title={t('Банковские счета')} hint={t('Остаток рассчитан сервером на сегодняшнюю дату по проведённым банковским операциям.')}
    empty={t('Банковских счетов пока нет. Счета открывает бухгалтер или администратор.')} searchPlaceholder={t('Банк, счёт или филиал')}
    columns={[
      {key: 'name', label: t('Счёт'), render: r => <><strong>{r.name}</strong><small className="fz-sub">{r.number}</small></>, search: r => r.name + ' ' + r.number},
      {key: 'bank', label: t('Банк')},
      {key: 'branch', label: t('Филиал')},
      {key: 'currency', label: t('Валюта')},
      {key: 'balance', label: t('Остаток'), numeric: true, render: r => <strong>{money(r.balance)} {r.currency}</strong>, search: () => ''},
      {key: 'active', label: t('Состояние'), render: r => r.active === false ? <Badge tone="muted">{t('Закрыт')}</Badge> : <Badge tone="ok">{t('Открыт')}</Badge>, search: () => ''}
    ]}/>;
}

export function BudgetsPage({currency = 'TJS'}) {
  const [range, setRange] = useState({from: monthStart(), to: today()});
  const [state, retry] = useResource('plan-fact:' + range.from + ':' + range.to, signal => api('/finance/plan-fact?' + new URLSearchParams(range), {signal}));
  const toolbar = <div className="fz-range">
    <label><span>{t('С')}</span><input type="date" value={range.from} max={range.to} onChange={e => e.target.value && setRange({...range, from: e.target.value})}/></label>
    <label><span>{t('По')}</span><input type="date" value={range.to} min={range.from} onChange={e => e.target.value && setRange({...range, to: e.target.value})}/></label>
  </div>;
  return <DataView state={state} onRetry={retry} title={t('План и факт по статьям')} toolbar={toolbar}
    hint={t('Факт включает проведённые кассовые и банковские операции по категории бюджета.')}
    empty={t('Бюджеты на выбранные месяцы не заданы.')} rowKey={r => r.month + ':' + r.categoryId + ':' + (r.branchId ?? '')}
    columns={[
      {key: 'month', label: t('Месяц'), render: r => dateText(r.month).slice(3)},
      {key: 'category', label: t('Статья'), render: r => <strong>{r.category}</strong>},
      {key: 'type', label: t('Направление'), render: r => r.type === 'income' ? t('Приход') : t('Расход'), search: r => r.type === 'income' ? t('Приход') : t('Расход')},
      {key: 'plan', label: t('План'), numeric: true, render: r => money(r.plan) + ' ' + currency, search: () => ''},
      {key: 'fact', label: t('Факт'), numeric: true, render: r => money(r.fact) + ' ' + currency, search: () => ''},
      {key: 'variance', label: t('Отклонение'), numeric: true, render: r => <span className={String(r.variance).startsWith('-') ? 'fz-negative' : 'fz-positive'}>{money(r.variance)}</span>, search: () => ''},
      {key: 'percent', label: t('Исполнение'), numeric: true, render: r => r.percent == null ? '—' : <span className="fz-meter"><i style={{width: Math.min(100, Number(r.percent)) + '%'}}/>{String(r.percent).replace('.', ',')}%</span>, search: () => ''}
    ]}/>;
}
