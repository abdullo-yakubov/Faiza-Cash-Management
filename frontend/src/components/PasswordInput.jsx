import React,{useId,useRef,useState} from 'react';
import {Eye,EyeOff,ArrowBigUpDash} from 'lucide-react';
import {t} from '../i18n/index.js';

// Кнопка показа пароля: type="button" (форма не отправляется), значение и позиция курсора сохраняются,
// размер поля не меняется. Предупреждение о Caps Lock появляется только пока поле в фокусе.
export function PasswordInput(props) {
  const [visible,setVisible]=useState(false),[caps,setCaps]=useState(false);
  const inputRef=useRef(null),hintId=useId();
  const toggle=()=>{
    const input=inputRef.current,start=input?.selectionStart,end=input?.selectionEnd;
    setVisible(value=>!value);
    requestAnimationFrame(()=>{input?.focus({preventScroll:true});if(start!=null)input?.setSelectionRange(start,end);});
  };
  const capsCheck=e=>setCaps(Boolean(e.getModifierState?.('CapsLock')));
  const Icon=visible?EyeOff:Eye;
  return <span className="password-input">
    <input {...props} ref={inputRef} type={visible?'text':'password'} aria-describedby={caps?hintId:props['aria-describedby']}
      onKeyDown={e=>{capsCheck(e);props.onKeyDown?.(e);}} onKeyUp={capsCheck} onBlur={e=>{setCaps(false);props.onBlur?.(e);}}/>
    <button className="password-visibility" type="button" title={visible?t('Скрыть пароль'):t('Показать пароль')} aria-label={visible?t('Скрыть пароль'):t('Показать пароль')} aria-pressed={visible} onClick={toggle} onMouseDown={e=>e.preventDefault()}>
      <Icon aria-hidden="true" size={18} strokeWidth={1.9}/>
    </button>
    {caps&&<span id={hintId} className="caps-hint" role="status"><ArrowBigUpDash size={14} aria-hidden="true"/>{t('Включён Caps Lock')}</span>}
  </span>;
}
