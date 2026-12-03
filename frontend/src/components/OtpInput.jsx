import React,{useRef,useState} from 'react';
import {t} from '../i18n/index.js';

// Шесть ячеек для TOTP-кода. Значение уходит в форму одним скрытым полем `name`.
// Вставка из буфера раскладывает цифры по ячейкам; стрелки, Backspace и Home/End работают как в обычном поле.
export function OtpInput({name='code',length=6,autoFocus=false,invalid=false,onComplete,label=t('Код из приложения')}) {
  const [digits,setDigits]=useState(()=>Array(length).fill(''));
  const refs=useRef([]);
  const focus=i=>refs.current[Math.max(0,Math.min(length-1,i))]?.focus();
  const update=(next,focusIndex)=>{
    setDigits(next);
    if(focusIndex!=null)requestAnimationFrame(()=>focus(focusIndex));
    if(next.every(Boolean))onComplete?.(next.join(''));
  };
  const fill=(start,text)=>{
    const chars=text.replace(/\D/g,'').slice(0,length-start).split('');
    if(!chars.length)return;
    const next=[...digits];chars.forEach((c,k)=>{next[start+k]=c;});
    update(next,start+chars.length);
  };
  const key=(i,e)=>{
    if(e.key==='Backspace'){e.preventDefault();const next=[...digits];if(next[i]){next[i]='';update(next,i);}else if(i>0){next[i-1]='';update(next,i-1);}}
    else if(e.key==='ArrowLeft'){e.preventDefault();focus(i-1);}
    else if(e.key==='ArrowRight'){e.preventDefault();focus(i+1);}
    else if(e.key==='Home'){e.preventDefault();focus(0);}
    else if(e.key==='End'){e.preventDefault();focus(length-1);}
  };
  return <fieldset className={'otp'+(invalid?' otp-invalid':'')}>
    <legend>{label}</legend>
    <div className="otp-cells">
      {digits.map((d,i)=><input key={i} ref={el=>{refs.current[i]=el;}} value={d} inputMode="numeric" autoComplete={i===0?'one-time-code':'off'} maxLength={length}
        aria-label={t('Цифра')+' '+(i+1)+' '+t('из')+' '+length} aria-invalid={invalid||undefined} autoFocus={autoFocus&&i===0}
        onChange={e=>fill(i,e.target.value)} onKeyDown={e=>key(i,e)} onPaste={e=>{e.preventDefault();fill(0,e.clipboardData.getData('text'));}} onFocus={e=>e.target.select()}/>)}
    </div>
    <input type="hidden" name={name} value={digits.join('')}/>
  </fieldset>;
}
