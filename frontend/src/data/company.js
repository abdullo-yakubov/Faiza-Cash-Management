// Сведения о компании и реестр партнёров (V10, A01.1–A01.2). Единственный источник для страниц
// «О компании» и «Партнёры»: других списков партнёров и брендов в интерфейсе нет.
// Каждая запись хранит адрес источника и дату проверки. Подробности: docs/v10/agent-01/PARTNERS_REGISTRY.md.
// Когда появятся серверные справочники (AGENT 03), эти записи станут их начальными данными с теми же полями.
import {t} from '../i18n/index.js';

export const checkedAt = '2026-12-04';
const site = 'https://faiza.tj/';
const partnersPage = 'https://faiza.tj/local-partners';
const infra = 'https://faiza.tj/infra';
const features = 'https://faiza.tj/features';

export const company = {
  legalName: t('ООО «Фаиза»'),
  brandName: 'FAIZA Distribution Company',
  founded: 1998,
  activity: t('Импорт и дистрибуция продуктов питания по всему Таджикистану'),
  claim: t('Компания называет себя лидирующей дистрибьюторской компанией Таджикистана и работает с производителями напрямую.'),
  source: site,
  email: 'info@faiza.tj',
  phone: '+992 880 788 880',
  hours: t('с 8:00 до 18:00'),
  channels: [
    {id: 'telegram', label: 'Telegram', url: 'https://t.me/faizadistr'},
    {id: 'whatsapp', label: 'WhatsApp', url: 'https://wa.me/992880788880'},
    {id: 'instagram', label: 'Instagram', url: 'https://www.instagram.com/faiza.llc'},
    {id: 'facebook', label: 'Facebook', url: 'https://www.facebook.com/faiza.llc.tj'}
  ]
};

// Ключевые показатели: заявления компании на её сайте; расхождения между страницами помечены.
export const facts = [
  {id: 'founded', value: '1998', label: t('Год основания'), source: site},
  {id: 'outlets', value: '6 000+', label: t('Торговых точек в обслуживании'), note: t('На странице «Маркетинг» указано «более 5 тысяч».'), disputed: true, source: features},
  {id: 'fleet', value: '60+', label: t('Автомобилей грузоподъёмностью 800–5 000 кг'), source: infra},
  {id: 'staff', value: '200+', label: t('Сотрудников, из них более 100 — в отделе продаж'), source: site},
  {id: 'contracts', value: '23+', label: t('Эксклюзивных контрактов с иностранными компаниями'), note: t('Перечень контрактов компания не публикует.'), source: 'https://faiza.tj/en'},
  {id: 'delivery', value: t('24 ч'), label: t('Срок доставки с момента заказа'), source: features}
];

export const branches = [
  {id: 'dushanbe', name: t('Головной офис'), city: t('Душанбе'), region: t('г. Душанбе'), address: t('ул. М. Мухаммадалиева, 15'), phone: '+992 880 788 880', note: t('Каталог vdushanbe.ru указывает адрес «ул. Фучика, 15»; адрес нужно уточнить у компании.'), source: site},
  {id: 'bokhtar', name: t('Филиал'), city: t('Бохтар'), region: t('Хатлонская область'), address: t('ул. Парамонова, 4'), phone: '+992 880 788 880', source: partnersPage},
  {id: 'khujand', name: t('Филиал'), city: t('Худжанд'), region: t('Согдийская область'), address: t('ул. Саида Носира, 45'), phone: '+992 900 001 113', source: partnersPage}
];

// Активная клиентская база по регионам: цифры с главной страницы сайта (русская версия).
export const coverage = {
  source: site,
  regions: [
    {id: 'dushanbe', name: t('Душанбе и РРП'), clients: 3145, share: 63},
    {id: 'sughd', name: t('Согдийская область'), clients: 1278, share: 18},
    {id: 'khatlon', name: t('Хатлонская область'), clients: 814, share: 16},
    {id: 'gbao', name: t('ГБАО'), clients: 156, share: 3}
  ]
};

export const warehouses = [
  {id: 'frozen', type: t('Камеры глубокой заморозки'), size: t('около 1 000 м³'), goods: t('Замороженная продукция'), source: infra},
  {id: 'chilled', type: t('Плюсовые камеры'), size: t('около 2 000 м²'), goods: t('Маргарин, жиры и масла, молочная продукция, рыбные консервы, сезонные фрукты'), source: infra},
  {id: 'dry', type: t('Сухие склады'), size: t('не менее 2 500 м²'), goods: t('Кондитерские изделия, макароны, детское питание'), source: infra},
  {id: 'mini', type: t('Мини-склады на оптовых рынках'), size: t('не указана'), goods: t('Оперативная отгрузка'), source: features}
];

export const capabilities = [
  {id: 'logistics', title: t('Логистика'), items: [t('Собственный автопарк, доставка до торговой точки'), t('Мониторинг транспорта в реальном времени'), t('GPS-оптимизация маршрутов'), t('Новые автомобили соответствуют нормам Евро-6')], source: infra},
  {id: 'sales', title: t('Продажи'), items: [t('Торговые представители принимают заказы на КПК'), t('Резервирование товара и просмотр остатков склада при заказе'), t('Колл-центр для приёма заказов по телефону')], source: infra},
  {id: 'marketing', title: t('Маркетинг'), items: [t('Ежемесячные дегустации брендов'), t('BTL-продвижение, наружная реклама, ТВ и радио'), t('Сезонные и еженедельные промо-акции'), t('Мерчандайзинг: выкладка и проверка ценников')], source: 'https://faiza.tj/marketing'}
];

export const categories = [t('Чай'), t('Напитки'), t('Молочная продукция'), t('Растительные масла'), t('Лимонады'), t('Соусы и приправы'), t('Консервы'), t('Кондитерские изделия'), t('Готовая кулинария')];

export const kinds = {manufacturer: t('Производитель'), brand: t('Бренд'), retail: t('Розничная сеть'), horeca: t('HoReCa'), mall: t('Торговый центр')};
export const evidence = {
  stated: {label: t('Назван в тексте сайта'), hint: t('Партнёр назван в отзыве или описании на faiza.tj.')},
  logo: {label: t('Только логотип'), hint: t('На faiza.tj есть только логотип со ссылкой; название определено по адресу ссылки.')},
  historical: {label: t('Историческое упоминание'), hint: t('Действие договора на дату проверки не подтверждено.')}
};

const P = (id, kind, name, fields) => ({id, kind, name, owner: '', country: '', category: '', evidence: 'stated', note: '', source: site, checkedAt, archived: false, website: '', ...fields});

export const partners = [
  P('ahmad-tea', 'manufacturer', 'Ahmad Tea', {owner: 'Ahmad Tea Ltd', country: t('Великобритания'), category: t('Чай'), website: 'https://www.ahmadtea.com/', note: t('Отзыв на сайте: глобальный бренд, представлен более чем в 80 странах. Сайт производителя Таджикистан не упоминает.')}),
  P('dobry', 'brand', t('Добрый'), {owner: t('«Мултон»'), country: t('Россия'), category: t('Соки и напитки'), website: 'https://dobry.ru/', note: t('Отзыв представителя ТМ «Добрый». Страница бренда на faiza.tj описывает производство на заводе в Щёлково.'), source: 'https://faiza.tj/b2b/dobry'}),
  P('gallina-blanca', 'brand', 'Gallina Blanca', {owner: 'GBfoods', category: t('Соусы и приправы'), website: 'https://www.thegbfoods.com/', note: t('Отзыв: сотрудничество с 2018 года.')}),
  P('maheev', 'brand', t('Махеевъ'), {owner: t('АО «Эссен Продакшн АГ»'), category: t('Соусы и приправы'), website: 'https://essenkf.ru/', note: t('Отзыв: сотрудничество более 6 лет.')}),
  P('aviko', 'manufacturer', 'Aviko', {owner: 'Royal Cosun', category: t('Замороженный картофель'), website: '', note: t('Отзыв экспорт-менеджера по СНГ: прямая работа с 2017 года. Сайт производителя при проверке был недоступен.'), source: 'https://faiza.tj/b2b/aviko'}),
  P('ona', 'brand', 'ONA', {note: t('Отзыв экспортного отдела. Страница бренда на faiza.tj содержит только название.'), source: 'https://faiza.tj/b2b/ona'}),
  ...[
    ['7utra', t('7 утра'), '7utra.ru'], ['aston', 'Aston', 'aston.ru'], ['moya-semia', t('Моя семья'), 'moya-semia.ru'], ['marsa', 'Marsa', 'marsa.com.tr'],
    ['ehrmann', 'Ehrmann', 'ehrmann.ru'], ['rich', 'Rich', 'rich-juice.me'], ['zatea', 'Zatea', 'zatea.ru'], ['epica', 'Epica', 'epica.ru'], ['hagris', 'Hagris', 'hagris.fi'],
    ['campina', 'Campina', 'frieslandcampina.ru'], ['1water', '1 Water Company', '1watercompany.ru'], ['master-milk', 'Master Milk', 'mastermilk.com'],
    ['coca-cola-hbc', 'Coca-Cola HBC', 'coca-colahellenic.com'], ['plavich', t('Плавыч'), 'plavich.ru'], ['dongsuh', 'Dongsuh', 'dongsuh.com'], ['pulpy', 'Pulpy', 'pulpy.ru'],
    ['uslada', t('Услада'), 'uslada.com'], ['martin', 'Martin Global Foods', 'martinglobalfoods.com'], ['vrsa', t('Воронежросагро'), 'mtd-vlg.ru']
  ].map(([id, name, domain]) => P(id, 'brand', name, {evidence: 'logo', website: 'https://' + domain + '/', note: t('Логотип со ссылкой на сайт бренда в блоке партнёров.')})),
  P('auchan', 'retail', t('ГП «Ашан»'), {country: t('Таджикистан'), note: t('Отзыв коммерческого директора.'), source: partnersPage}),
  P('bukhoro', 'horeca', t('Ресторан «Бухоро»'), {country: t('Таджикистан'), note: t('Отзыв директора.'), source: partnersPage}),
  P('sait-efendi', 'horeca', t('Ресторан «Саит Эфенди»'), {country: t('Таджикистан'), note: t('Отзыв директора.'), source: partnersPage}),
  P('segafredo', 'horeca', t('Кафе Segafredo'), {country: t('Таджикистан'), note: t('Отзыв управляющего.'), source: partnersPage}),
  ...[
    ['paykar', t('Пайкар'), 'retail', 'https://paykar.tj/'], ['foodmaster', 'Foodmaster', 'retail', 'https://foodmaster.tj/'], ['schiever', 'Schiever', 'retail', 'https://schiever.tj/'],
    ['chicken-tj', 'Chicken.tj', 'horeca', 'https://chicken.tj/'], ['rudaki-plaza', 'Rudaki Plaza', 'mall', 'https://www.facebook.com/rudakiplaza127']
  ].map(([id, name, kind, website]) => P(id, kind, name, {country: t('Таджикистан'), evidence: 'logo', website, note: t('Логотип в блоке «Ключевые партнёры».'), source: partnersPage}))
];

export const sources = [site, 'https://faiza.tj/en', features, infra, 'https://faiza.tj/marketing', partnersPage, 'https://faiza.tj/b2b/ahmadtea', 'https://faiza.tj/b2b/dobry', 'https://faiza.tj/b2b/aviko', 'https://faiza.tj/b2b/ona'];

// Доли продаж по регионам за 2022 год — из презентации компании 2022 года, переданной для дипломного проекта.
// Исторические данные: не пересчитываются из базы и не описывают текущее положение компании.
export const sales2022 = {
  source: t('Презентация ООО «Фаиза», 2022 год'),
  regions: [
    {id: 'dushanbe', name: t('Душанбе'), share: 50.66},
    {id: 'sughd', name: t('Согдийская область'), share: 17.70},
    {id: 'khatlon', name: t('Хатлонская область'), share: 16.28},
    {id: 'rrp', name: t('Районы республиканского подчинения'), share: 12.25},
    {id: 'gbao', name: t('ГБАО'), share: 3.11},
  ],
};
