import React from 'react';
import {LockKeyhole} from '../components/icons.jsx';
import {Pager,Empty} from '../components/ui';
import {usersPageContract} from '../services/contracts.js';
import {rolesText} from '../utils/format.js';
import {t} from '../i18n/index.js';
import {StatusBadge} from '../components/StatusBadge.jsx';

export function UsersPage({data,user,boxes=[],access=[],onModal,onToggle,onRevoke,onResetPassword,onResetTwoFactor,onPage}) {
  const page=usersPageContract(data);
  return <section className="panel">
    <div className="panel-heading">
      <div><h2>{t('Сотрудники и доступ к кассам')}</h2><p>{t('Права применяются сервером. Доступ к каждой кассе назначается отдельно.')}</p></div>
      <button className="button secondary" disabled={!page.items.length} onClick={()=>onModal({kind:'access',users:page.items})}><LockKeyhole size={18}/>{t('Выдать доступ к кассе')}</button>
    </div>
    <div className="table-scroll"><table>
      <thead><tr><th>{t('Сотрудник')}</th><th>{t('Логин')}</th><th>{t('Роль')}</th><th>{t('Состояние')}</th><th>{t('Назначенные кассы')}</th><th>{t('Действия')}</th></tr></thead>
      <tbody>{page.items.map(row=>{
        const assignments=access.filter(item=>item.userId===row.id);
        return <tr key={row.id}>
          <td><strong>{row.fullName||t('Имя не указано')}</strong></td>
          <td>{row.login}</td>
          <td>{rolesText(row.roles)}</td>
          <td><StatusBadge status={row.active?'active':'inactive'}/></td>
          <td>{assignments.length?assignments.map(item=>{
            const boxName=boxes.find(box=>box.id===item.cashboxId)?.name||`${t('Касса №')}${item.cashboxId}`;
            return <div className="access-assignment" key={`${item.userId}:${item.cashboxId}`}>
              <span>{boxName}</span>
              <button className="text-btn" aria-label={`${t('Отозвать доступ:')} ${row.fullName} — ${boxName}`} onClick={()=>onRevoke(item,row.fullName,boxName)}>{t('Отозвать')}</button>
            </div>;
          }):<span className="muted">{t('Нет назначенных касс')}</span>}</td>
          <td><div className="row-actions"><button className="text-btn" onClick={()=>onModal({kind:'editUser',row})}>{t('Изменить')}</button>{row.id!==user.id&&<>{onResetPassword&&<button className="text-btn" onClick={()=>onResetPassword(row)}>{t('Сбросить пароль')}</button>}{onResetTwoFactor&&row.twoFactorEnabled&&<button className="text-btn" onClick={()=>onResetTwoFactor(row)}>{t('Сбросить второй фактор')}</button>}<button className="text-btn" onClick={()=>onToggle(row)}>{row.active?t('Отключить'):t('Включить')}</button></>}</div></td>
        </tr>;
      })}</tbody>
    </table>{!page.items.length&&<Empty text={t('Сотрудники не найдены. Измените поиск или добавьте пользователя.')}/>}</div>
    <Pager index={page.page} total={page.total} onChange={onPage}/>
  </section>;
}
