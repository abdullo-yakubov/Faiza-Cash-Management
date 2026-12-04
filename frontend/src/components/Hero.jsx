import React from 'react';
import {Wallet, Building2} from './icons.jsx';
import {serverNow} from '../services/api.js';
import {t, locale} from '../i18n/index.js';
import bazaar from '../assets/photos/bazaar.webp';
import market from '../assets/photos/market.webp';

// Приветствие зависит от времени Душанбе по часам сервера, а не от часов компьютера.
function greeting() {
  const hour = Number(new Intl.DateTimeFormat('en-GB', {timeZone: 'Asia/Dushanbe', hour: '2-digit', hourCycle: 'h23'}).format(new Date(serverNow())));
  if (hour < 5) return t('Доброй ночи');
  if (hour < 12) return t('Доброе утро');
  if (hour < 18) return t('Добрый день');
  return t('Добрый вечер');
}

// Баннер главной: фото базара в Душанбе, приветствие, дата и текущая касса. Заголовок страницы — внутри баннера.
export function OverviewHero({user, box, children}) {
  const date = new Intl.DateTimeFormat(locale, {timeZone: 'Asia/Dushanbe', weekday: 'long', day: 'numeric', month: 'long', year: 'numeric'}).format(new Date(serverNow()));
  return <section className="fc-hero">
    <img className="fc-hero-photo" src={bazaar} alt="" width="1400" height="480" decoding="async" fetchPriority="high"/>
    <div className="fc-hero-body">
      <p className="fc-hero-date">{date}</p>
      <h1 id="main-title" tabIndex={-1}>{greeting()}, {user.fullName}</h1>
      {box && <p className="fc-hero-meta">
        <span><Wallet size={18} aria-hidden="true"/>{box.name}</span>
        {box.branch && <span><Building2 size={18} aria-hidden="true"/>{box.branch}</span>}
      </p>}
    </div>
    {children && <div className="fc-hero-actions">{children}</div>}
    <small className="fc-hero-credit">{t('Фото: базар Душанбе, Unsplash')}</small>
  </section>;
}

// Фото-обложка в заголовке раздела торговых представителей: деньги торговых точек начинаются на рынке.
export function PagePhoto({page}) {
  if (page !== 'representatives') return null;
  return <figure className="fc-page-photo" aria-hidden="true"><img src={market} alt="" width="900" height="700" loading="lazy" decoding="async"/></figure>;
}
