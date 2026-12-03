import React,{useEffect,useRef,useState} from 'react';
import {LayoutDashboard,ArrowLeftRight,Tags,ChartNoAxesCombined,ShieldCheck,Settings,LogOut,Plus,ArrowUpRight,Sun,Moon,Monitor,X,Menu,Building2,Check,Database,Clock,HandCoins,Vault,ReceiptText,FileText,Truck,Handshake,UserCog} from 'lucide-react';
import {api,ApiError,setToken,restoreSession,download} from '../services/api.js';
import {usersPageContract} from '../services/contracts.js';
import {usePageData} from '../hooks/usePageData.js';
import {useRoute} from '../hooks/useRoute.js';
import {operationParams} from '../utils/route.js';
import {rolesText,records} from '../utils/format.js';
import {Brand,Empty,CashCard,Field,LanguageButton} from '../components/ui';
import {Dialog} from '../components/Dialog';
import {PageState} from '../components/PageState';
import {ErrorBoundary} from '../components/ErrorBoundary';
import {OperationDialog} from '../components/OperationDialog';
import {FinanceFilters,FinanceStats,FinanceCharts} from '../components/FinancePanels';
import {OperationsTable,OperationFilters} from '../components/OperationsTable';
import {Login,PasswordChange,PasswordForm} from '../pages/Login';
import {TwoFactorPanel,TwoFactorRequired} from '../pages/TwoFactor.jsx';
import {UsersPage} from '../pages/UsersPage';
import {ReportsPage} from '../pages/ReportsPage';
import {AuditFilters} from '../components/AuditFilters';
import {AuditPage} from '../pages/AuditPage';
import {BranchesPage} from '../pages/BranchesPage.jsx';
import {TransfersPage} from '../pages/TransfersPage.jsx';
import {DebtsPage} from '../pages/DebtsPage.jsx';
import {RepresentativesPage} from '../pages/RepresentativesPage.jsx';
import {ShiftsPage} from '../pages/ShiftsPage.jsx';
import {DashboardPage} from '../pages/DashboardPage.jsx';
import {BackupsPage} from '../pages/BackupsPage.jsx';
import {OpeningBalance} from '../components/Finance.jsx';
import {t} from '../i18n/index.js';

const navigation=[
  {label:t('Работа с деньгами'),items:[['overview',t('Обзор'),LayoutDashboard],['dashboard',t('Аналитика'),ChartNoAxesCombined],['operations',t('Операции'),ReceiptText],['shifts',t('Кассовые смены'),Clock],['transfers',t('Переводы'),ArrowLeftRight],['debts',t('Задолженности'),HandCoins],['reports',t('Отчёты'),FileText]]},
  {label:t('Организация'),items:[['branches',t('Филиалы'),Building2],['representatives',t('Торговые представители'),Truck]]},
  {label:t('Справочники'),items:[['cashboxes',t('Кассы'),Vault],['counterparties',t('Контрагенты'),Handshake],['categories',t('Категории'),Tags]]},
  {label:t('Администрирование'),items:[['audit',t('Журнал аудита'),ShieldCheck],['users',t('Пользователи'),UserCog],['backups',t('Резервные копии'),Database],['settings',t('Настройки'),Settings]]}
];
const titles=Object.fromEntries(navigation.flatMap(g=>g.items.map(([id,title])=>[id,title])));
const subtitles={overview:t('Остатки и движение наличных по проведённым документам.'),dashboard:t('Показатели по кассам, филиалам и задолженностям.'),operations:t('Черновики и проведённые кассовые документы.'),shifts:t('Открытие, закрытие и история кассовых смен.'),transfers:t('Перемещение наличных между кассами и филиалами.'),debts:t('Контрагенты, основания и частичные оплаты.'),branches:t('Филиалы, кассы и доступы сотрудников.'),representatives:t('Деньги торговых точек: от представителя до кассы.'),reports:t('Движение денег, категории и учебная кассовая книга.'),cashboxes:t('Доступные кассы и текущие остатки.'),counterparties:t('Клиенты, поставщики и сотрудники.'),categories:t('Категории прихода и расхода.'),audit:t('Кто, когда и какое действие выполнил.'),users:t('Сотрудники, роли и доступ к кассам.'),backups:t('Создание и проверка целостности копий базы данных.'),settings:t('Параметры организации и вашей учётной записи.')};
export default function App(){
  const [user,setUser]=useState(null),[boot,setBoot]=useState(true),[route,navigate]=useRoute();
  const [revision,setRevision]=useState(0),[modal,setModal]=useState(null),[busy,setBusy]=useState(false),[busyLabel,setBusyLabel]=useState(''),[formError,setFormError]=useState(''),[actionError,setActionError]=useState(''),[notice,setNotice]=useState(''),[mobile,setMobile]=useState(false),[theme,setTheme]=useState(()=>localStorage.getItem('faiza-theme')||'system');
  const pending=useRef(false);
  const admin=Boolean(user?.roles.includes('admin')),accountant=admin||Boolean(user?.roles.includes('accountant')),auditAllowed=accountant||Boolean(user?.roles.some(r=>['manager','auditor'].includes(r))),canWrite=accountant||Boolean(user?.roles.includes('cashier')),canCollect=accountant||Boolean(user?.roles.includes('manager'));
  const enabled=Boolean(user&&!user.mustChangePassword&&!user.twoFactorSetupRequired);
  useEffect(()=>{let active=true;restoreSession().then(u=>active&&setUser(u)).catch(()=>{}).finally(()=>active&&setBoot(false));return()=>{active=false;};},[]);
  useEffect(()=>{
    const system=window.matchMedia('(prefers-color-scheme: dark)');
    const apply=()=>{document.documentElement.dataset.theme=theme==='system'?(system.matches?'dark':'light'):theme;};
    apply();localStorage.setItem('faiza-theme',theme);
    system.addEventListener('change',apply);
    return()=>system.removeEventListener('change',apply);
  },[theme]);
  useEffect(()=>{if(!notice)return;const timer=setTimeout(()=>setNotice(''),6000);return()=>clearTimeout(timer);},[notice]);
  useEffect(()=>{setActionError('');setMobile(false);setModal(null);},[route.page]);
  useEffect(()=>{
    if(!mobile)return;
    const overflow=document.body.style.overflow,previous=document.activeElement;
    document.body.style.overflow='hidden';document.querySelector('.sidebar a.active')?.focus();
    const close=e=>{if(e.key==='Escape')setMobile(false);};document.addEventListener('keydown',close);
    return()=>{document.body.style.overflow=overflow;document.removeEventListener('keydown',close);if(previous?.isConnected)previous.focus();};
  },[mobile]);
  const refresh=()=>setRevision(v=>v+1);
  const resources=usePageData('resources:'+user?.id+':'+revision,async signal=>{
    const [boxes,categories,parties,org,roles,access,auditOptions,representatives]=await Promise.all([...['/cashboxes','/categories','/counterparties','/settings','/roles'].map(path=>api(path,{signal})),admin?api('/access',{signal}):Promise.resolve([]),auditAllowed?api('/audit/options',{signal}):Promise.resolve(null),canCollect?api('/representatives',{signal}):Promise.resolve([])]);
    return {boxes,categories,parties,org,roles,access,auditOptions,representatives};
  },enabled);
  const refs=resources.data||{boxes:[],categories:[],parties:[],org:{name:t('ООО «Фаиза»'),currency:'TJS'},roles:[]};
  useEffect(()=>{if(resources.status==='success'&&!refs.boxes.some(b=>String(b.id)===route.box)){navigate({box:String(refs.boxes[0]?.id||''),index:1},{replace:true});}},[resources.status,resources.data,route.box,navigate]);
  const key=JSON.stringify({route,user:user?.id,revision,ready:resources.status});
  const page=usePageData(key,async signal=>{
    if(route.page==='users'&&!admin||['audit','debts'].includes(route.page)&&!auditAllowed)throw new ApiError(t('Этот раздел недоступен для вашей роли.'),403);
    if(['overview','operations','reports'].includes(route.page)){
      if(!route.box)return {emptyCashbox:true};
      const base=new URLSearchParams({cashboxId:route.box,from:route.from,to:route.to});
      if(route.page==='operations'){
        const filter=operationParams(route);filter.set('page',route.index);filter.set('pageSize',15);
        return {rows:await api('/operations?'+filter,{signal})};
      }
      const [summary,points,distribution]=await Promise.all([api('/summary?'+base,{signal}),api('/analytics?'+base,{signal}),api('/category-summary?'+base,{signal})]);
      if(route.page==='reports'){base.set('page',route.index);base.set('pageSize',15);return {summary,points,distribution,book:await api('/reports/cashbook?'+base,{signal})};}
      base.set('pageSize',6);base.set('sort','date_desc');return {summary,points,distribution,rows:await api('/operations?'+base,{signal})};
    }
    if(route.page==='dashboard')return await api('/dashboard',{signal});
    if(route.page==='branches')return await api('/branches',{signal});
    if(route.page==='transfers')return {boxes:refs.boxes};
    if(route.page==='shifts')return {boxes:refs.boxes};
    if(route.page==='debts')return {parties:refs.parties,boxes:refs.boxes};
    if(route.page==='representatives')return {users:refs.representatives,parties:refs.parties,boxes:refs.boxes};
    if(route.page==='users')return usersPageContract(await api('/users?'+new URLSearchParams({page:route.index,pageSize:15,...(route.q?{q:route.q}:{})}),{signal}));
    if(route.page==='audit'){
      const filter=new URLSearchParams({page:route.index,pageSize:15,from:route.from+'T00:00:00+05:00',to:route.to+'T23:59:59.9999999+05:00',includeTechnical:route.technical});
      for(const name of ['action','entity','userId'])if(route[name])filter.set(name,route[name]);
      return {events:await api('/audit?'+filter,{signal}),options:refs.auditOptions};
    }
    if(route.page==='backups'){if(!admin)throw new ApiError(t('Этот раздел доступен только администратору.'),403);return await api('/backups',{signal});}
    if(route.page==='settings')return refs.org;
    if(route.page==='cashboxes')return refs.boxes;
    return await api('/'+route.page+(route.q?'?q='+encodeURIComponent(route.q):''),{signal});
  },enabled&&resources.status==='success');
  const state=resources.status!=='success'?resources:page;
  const body=page.data;
  function change(changes,options={replace:true}){navigate(changes,options);}
  function go(page,extra={}){navigate({page,index:1,q:'',type:'',status:'',categoryId:'',counterpartyId:'',...extra});}
  function openModal(value){setFormError('');setModal({...value,key:value.key||crypto.randomUUID()});}
  async function task(run,{close=true,message=t('Изменения сохранены'),label=t('Сохранение…'),form=true,reload=true}={}){
    if(pending.current)return;
    pending.current=true;setBusy(true);setBusyLabel(label);setFormError('');setActionError('');
    try{const result=await run();if(close)setModal(null);if(message)setNotice(message);if(reload)refresh();return result;}
    catch(error){(form?setFormError:setActionError)(error.message);return null;}
    finally{pending.current=false;setBusy(false);setBusyLabel('');}
  }
  function startOperation(type,row=null){openModal({kind:'operation',type,row,box:route.box,categories:refs.categories,parties:refs.parties});}
  async function details(row){const result=await task(()=>api('/operations/'+row.id),{close:false,message:'',label:t('Загрузка документа…'),form:false,reload:false});if(result)openModal({kind:'details',row:result,categories:refs.categories,parties:refs.parties});}
  async function saveModal(data){
    const m=modal;let path,method='POST',payload=data;
    if(m.kind==='operation'){payload={...data,clearCounterparty:data.counterpartyId===null};path='/operations'+(m.row?'/'+m.row.id:'');method=m.row?'PATCH':'POST';}
    if(m.kind==='confirm'){path='/operations/'+m.row.id+'/post';payload={expectedVersion:m.row.version};}
    if(m.kind==='remove'){path='/operations/'+m.row.id+'?version='+m.row.version;method='DELETE';payload=undefined;}
    if(m.kind==='reverse')path='/operations/'+m.row.id+'/reversals';
    if(m.kind==='categories'){path='/categories';payload={...data,parentId:null};}
    if(m.kind==='counterparties')path='/counterparties';
    if(m.kind==='cashboxes'){path='/cashboxes';payload={...data,currencyId:Number(data.currencyId),branchId:Number(data.branchId),balanceLimit:data.balanceLimit||null};}
    if(m.kind==='users'){path='/users';payload={...data,mustChangePassword:true};}
    if(m.kind==='resetPassword'){path='/users/'+m.row.id+'/password-reset';payload={newPassword:data.newPassword};}
    if(m.kind==='resetTwoFactor'){path='/users/'+m.row.id+'/two-factor-reset';payload=undefined;}
    if(m.kind==='access'){path='/access';payload={userId:data.userId,cashboxId:Number(data.cashboxId)};}
    if(m.kind==='revokeAccess'){path='/access/'+m.access.userId+'/'+m.access.cashboxId;method='DELETE';payload=undefined;}
    if(m.kind==='directoryEdit'){path='/'+m.directory+'/'+m.row.id;method='PATCH';payload={name:data.name,active:data.active==='true'};}
    if(m.kind==='editUser'){path='/users/'+m.row.id;method='PATCH';payload={fullName:data.fullName,roles:data.roles};}
    const result=await task(()=>api(path,{method,body:payload}),{close:!['operation','confirm','reverse'].includes(m.kind),message:m.kind==='operation'?t('Черновик сохранён. Проверьте и проведите документ.'):m.kind==='confirm'?t('Документ проведён. Остаток обновлён.'):m.kind==='reverse'?t('Обратный черновик создан. Проведите его для изменения остатка.'):m.kind==='resetPassword'?t('Пароль сброшен; сотрудник должен установить новый при следующем входе.'):m.kind==='revokeAccess'?t('Доступ к кассе отозван.'):t('Изменения сохранены')});
    if(result&&['operation','confirm','reverse'].includes(m.kind)){try{openModal({kind:'details',row:await api('/operations/'+result.id),categories:refs.categories,parties:refs.parties});}catch(e){setFormError(e.message);}}
  }
  async function exportFile(format){
    const params=route.page==='operations'?operationParams(route):new URLSearchParams({cashboxId:route.box,from:route.from,to:route.to});
    if(route.page==='operations'&&!route.status)params.set('status','all');
    await task(()=>download('/reports/cash.'+format+'?'+params,'Faiza-Cash.'+format),{close:false,message:t('Файл подготовлен для скачивания'),label:t('Подготовка файла…'),form:false,reload:false});
  }
  async function addDirectory(){if(route.page==='cashboxes'){try{const [currencies,branches]=await Promise.all([api('/currencies'),api('/branches?active=true')]);openModal({kind:'cashboxes',currencies,branches});}catch(e){setActionError(e.message);}}else openModal({kind:route.page});}
  const onPage=index=>change({index});
  const resetFilters=()=>change({q:'',type:'',status:'',categoryId:'',counterpartyId:'',sort:'date_desc',index:1});
  if(boot)return <div className="splash"><Brand/><span className="loader"/>{t('Восстановление сеанса…')}</div>;
  if(!user)return <Login onLogin={u=>{setUser(u);refresh();}}/>;
  if(user.mustChangePassword)return <PasswordChange onDone={()=>setUser({...user,mustChangePassword:false})}/>;
  const signIn=()=>{setToken(null);setUser(null);};
  const logout=()=>task(async()=>{await api('/auth/logout',{method:'POST'});signIn();},{message:'',form:false});
  if(user.twoFactorSetupRequired)return <TwoFactorRequired onLogout={logout} onDone={()=>setUser({...user,twoFactorSetupRequired:false,twoFactorEnabled:true})}/>;
  return <div className="app-shell">
    {mobile&&<button className="menu-scrim" aria-label={t('Закрыть меню')} onClick={()=>setMobile(false)}/>}
    <aside className={'sidebar '+(mobile?'open':'')} aria-label={t('Основная навигация')}><Brand/><div className="workspace"><span className="workspace-icon"><Building2 size={20}/></span><div><strong>{refs.org.name}</strong><small>{t('Кассовый учёт')}</small></div></div><nav>{navigation.map(group=>{const items=group.items.filter(([id])=>!(id==='users'&&!admin)&&!(['audit','debts'].includes(id)&&!auditAllowed)&&!(id==='backups'&&!admin));return <div key={group.label} className="nav-group"><div className="nav-label">{group.label}</div>{items.map(([id,label,Icon])=><a key={id} className={route.page===id?'active':''} href={'#/'+id} aria-current={route.page===id?'page':undefined} onClick={e=>{if(e.ctrlKey||e.metaKey||e.shiftKey)return;e.preventDefault();go(id);}}><Icon size={20}/>{label}</a>)}</div>;})}</nav><div className="sidebar-bottom"><div className="profile"><span className="avatar">{user.fullName.slice(0,1)||t('С')}</span><div><strong title={user.fullName}>{user.fullName}</strong><small>{rolesText(user.roles)}</small></div><button className="icon-btn" title={t('Выйти')} aria-label={t('Выйти из системы')} disabled={busy} onClick={logout}><LogOut size={19}/></button></div></div></aside>
    <main><header className="topbar"><button className="mobile-menu icon-btn" aria-label={t('Открыть меню')} aria-expanded={mobile} onClick={()=>setMobile(v=>!v)}><Menu/></button><div className="breadcrumb">Faiza Cash <span>/</span><strong>{titles[route.page]}</strong></div><div className="top-actions"><span className="connection">{t('Время Душанбе · TJS')}</span><LanguageButton/><button className="icon-btn" title={({light:t('Тема: светлая'),dark:t('Тема: тёмная'),system:t('Тема: как в системе')})[theme]} aria-label={t('Сменить тему')} onClick={()=>setTheme(value=>({light:'dark',dark:'system',system:'light'})[value]||'light')}>{theme==='light'?<Sun size={20}/>:theme==='dark'?<Moon size={20}/>:<Monitor size={20}/>}</button></div></header>
    <div className="content page-enter" key={route.page}><div className="page-heading"><div><h1 id="main-title" tabIndex={-1}>{titles[route.page]}</h1><p>{subtitles[route.page]}</p></div><div className="heading-actions">{['overview','operations'].includes(route.page)&&canWrite&&<><button className="button secondary" disabled={busy||resources.status!=='success'||!refs.boxes.some(b=>b.active)} onClick={()=>startOperation('expense')}><ArrowUpRight size={19}/>{t('Новый расход')}</button><button className="button primary" disabled={busy||resources.status!=='success'||!refs.boxes.some(b=>b.active)} onClick={()=>startOperation('income')}><Plus size={19}/>{t('Новый приход')}</button></>}{['cashboxes','categories','counterparties','users'].includes(route.page)&&(admin||accountant&&['categories','counterparties'].includes(route.page))&&<button className="button primary" disabled={busy||resources.status!=='success'} onClick={addDirectory}><Plus size={19}/>{route.page==='users'?t('Добавить сотрудника'):t('Добавить')}</button>}</div></div>
    {actionError&&<div className="error" role="alert"><span>{actionError}</span><button className="icon-btn" title={t('Закрыть сообщение')} aria-label={t('Закрыть сообщение')} onClick={()=>setActionError('')}><X size={19}/></button></div>}
    {notice&&<div role="status" className="toast"><Check size={20}/><span>{notice}</span><button aria-label={t('Закрыть уведомление')} onClick={()=>setNotice('')}><X size={18}/></button></div>}
    {busyLabel&&<div className="action-progress" role="status">{busyLabel}</div>}
    {resources.status==='success'&&['overview','operations','reports'].includes(route.page)&&<FinanceFilters route={route} boxes={refs.boxes} onChange={change} onRefresh={refresh}/>}
    {resources.status==='success'&&route.page==='operations'&&<section className="panel filters-panel"><div className="panel-heading"><h2>{t('Фильтры операций')}</h2></div><OperationFilters route={route} categories={refs.categories} parties={refs.parties} onChange={change} onReset={resetFilters}/></section>}
    {resources.status==='success'&&route.page==='users'&&admin&&<div className="table-filters"><label className="search-label">{t('Поиск сотрудников')}<input value={route.q} onChange={e=>change({q:e.target.value,index:1})} placeholder={t('Имя или логин')}/></label></div>}
    {resources.status==='success'&&['categories','counterparties'].includes(route.page)&&<div className="table-filters"><label className="search-label">{t('Поиск по названию')}<input value={route.q} onChange={e=>change({q:e.target.value,index:1})} placeholder={t('Введите название')}/></label></div>}
    {resources.status==='success'&&route.page==='audit'&&auditAllowed&&<AuditFilters route={route} options={refs.auditOptions} onChange={change}/>}
    <ErrorBoundary resetKey={route.page+':'+revision} onRetry={refresh} onHome={()=>go('overview')}><PageState state={state} onRetry={refresh} onLogin={signIn}>
      {body?.emptyCashbox?<section className="panel"><Empty text={admin?t('Добавьте первую кассу в разделе «Кассы». Затем создайте категории и зарегистрируйте приход.'):t('Доступных касс нет. Попросите администратора назначить вам доступ.')}/></section>:<>
      {route.page==='dashboard'&&resources.status==='success'&&<DashboardPage onDocument={details} currency={refs.org.currency} boxes={refs.boxes} categories={refs.categories} parties={refs.parties}/>}
      {route.page==='branches'&&body&&<BranchesPage admin={admin} onChange={refresh}/>}
      {route.page==='transfers'&&body&&<TransfersPage boxes={body.boxes} currency={refs.org.currency} admin={admin} canWrite={canWrite}/>}
      {route.page==='shifts'&&body&&<ShiftsPage boxes={body.boxes} currency={refs.org.currency} canWrite={canWrite}/>}
      {route.page==='debts'&&body&&<DebtsPage users={refs.representatives} canCancel={accountant} parties={body.parties} boxes={body.boxes} currency={refs.org.currency} canWrite={canCollect}/>}
      {route.page==='representatives'&&body&&<RepresentativesPage users={body.users} parties={body.parties} boxes={body.boxes} currency={refs.org.currency} userId={user.id} canCreate={canCollect} canAccept={canWrite} canCancel={accountant} canReport={auditAllowed}/>} 
      {route.page==='overview'&&body&&<><FinanceStats summary={body.summary} currency={refs.org.currency}/><FinanceCharts points={body.points} distribution={body.distribution} currency={refs.org.currency}/><section className="panel"><div className="panel-heading"><div><h2>{t('Последние операции')}</h2><p>{t('Черновики не влияют на остаток.')}</p></div><button className="text-btn" onClick={()=>go('operations')}>{t('Открыть журнал')}</button></div><OperationsTable data={body.rows} currency={refs.org.currency} onDetails={details} preview/></section></>}
      {route.page==='operations'&&body&&<section className="panel"><div className="panel-heading"><h2>{t('Журнал операций')}</h2><div className="row-actions"><button className="button secondary" disabled={busy} onClick={()=>exportFile('csv')}>{t('Скачать CSV')}</button><button className="button secondary" disabled={busy} onClick={()=>exportFile('pdf')}>{t('Скачать PDF')}</button></div></div><p className="export-explanation">{t('Экспорт: все найденные записи с выбранными фильтрами, включая черновики, если они выбраны.')}</p><OperationsTable data={body.rows} currency={refs.org.currency} onDetails={details} onPage={onPage}/></section>}
      {route.page==='reports'&&body&&<ReportsPage book={body.book} points={body.points} distribution={body.distribution} currency={refs.org.currency} onPage={onPage} onExport={exportFile} onDetails={details} busy={busy}/>}
      {route.page==='cashboxes'&&body&&<div className="directory-grid">{body.map(box=><CashCard key={box.id+':'+revision} box={box} currency={refs.org.currency} onOpen={()=>go('operations',{box:String(box.id)})} onEdit={admin?()=>openModal({kind:'directoryEdit',directory:'cashboxes',row:box}):null}><OpeningBalance box={box} currency={refs.org.currency} canEdit={admin} onSaved={refresh}/></CashCard>)}{!body.length&&<section className="panel"><Empty text={t('Кассы не найдены. Администратор может добавить кассу и назначить доступ сотрудникам.')}/></section>}</div>}
      {['categories','counterparties'].includes(route.page)&&Array.isArray(body)&&<section className="panel"><div className="panel-heading"><h2>{titles[route.page]}</h2><span className="muted">{records(body.length)}</span></div><div className="table-scroll"><table><thead><tr><th>{t('Название')}</th><th>{route.page==='categories'?t('Направление'):t('Тип')}</th><th>{t('Состояние')}</th><th>{t('Действия')}</th></tr></thead><tbody>{body.map(row=><tr key={row.id}><td><strong>{row.name}</strong>{row.taxCode&&<small>{t('ИНН')} {row.taxCode}</small>}</td><td>{({income:t('↓ Приход'),expense:t('↑ Расход'),client:t('Клиент'),supplier:t('Поставщик'),employee:t('Сотрудник'),other:t('Прочее')})[row.type||row.kind]}</td><td><span className={'badge '+(row.active?'posted':'archived')}>{row.active?t('Активен'):t('Архив')}</span></td><td>{accountant?<button className="text-btn" onClick={()=>openModal({kind:'directoryEdit',directory:route.page,row})}>{t('Изменить')}</button>:t('Только просмотр')}</td></tr>)}</tbody></table>{!body.length&&<Empty text={t('Записи не найдены. Измените поиск или добавьте запись в справочник.')}/>}</div></section>}
      {route.page==='users'&&admin&&body&&<><UsersPage data={body} user={user} boxes={refs.boxes} access={refs.access||[]} onModal={openModal} onRevoke={(assignment,userName,boxName)=>openModal({kind:'revokeAccess',access:assignment,userName,boxName})} onResetPassword={row=>openModal({kind:'resetPassword',row})} onResetTwoFactor={row=>openModal({kind:'resetTwoFactor',row})} onToggle={row=>task(()=>api('/users/'+row.id,{method:'PATCH',body:{active:!row.active}}),{form:false})} onPage={onPage}/></>}
      {route.page==='audit'&&auditAllowed&&body&&<AuditPage data={body.events} options={body.options} route={route} onChange={change} onPage={onPage}/>}
      {route.page==='backups'&&admin&&body&&<BackupsPage data={body} onRefresh={refresh} busy={busy} setBusy={setBusy} setNotice={setNotice} setError={setActionError}/>}
      {route.page==='settings'&&body&&<section className="panel settings-panel"><h2>{t('Организация')}</h2><p className="muted">{t('Учёт в сомони (TJS). Часовой пояс — Душанбе (UTC+5).')}</p><form key={revision} onSubmit={e=>{e.preventDefault();const data=Object.fromEntries(new FormData(e.currentTarget));data.currency='TJS';task(()=>api('/settings',{method:'PUT',body:data}),{form:false});}}><Field label={t('Название организации *')}><input name="name" required maxLength={160} defaultValue={body.name} disabled={!admin}/></Field><Field label={t('Валюта учёта')}><input value={t('TJS — сомони')} readOnly aria-describedby="currency-hint"/></Field><p id="currency-hint" className="field-hint">{t('В проекте используется одна валюта — TJS. Изменение валюты после начала учёта запрещено.')}</p>{admin?<button className="button primary" disabled={busy}>{t('Сохранить настройки')}</button>:<p className="muted">{t('Настройки организации изменяет администратор.')}</p>}</form><hr/><h2>{t('Безопасность учётной записи')}</h2><p className="muted">{t('После смены пароля все остальные сеансы завершатся.')}</p><button className="button secondary" onClick={()=>openModal({kind:'password'})}>{t('Сменить пароль')}</button> <button className="button secondary" onClick={()=>openModal({kind:'twoFactor'})}>{user.twoFactorEnabled?t('Двухфакторный вход: включён'):t('Настроить двухфакторный вход')}</button><hr/><h2>{t('О системе')}</h2><p className="muted">{t('Интерфейс React передаёт запросы в API ASP.NET Core. Бизнес-правила проверяют операцию, PostgreSQL хранит документы и аудит. Учебное приложение; документы не являются официальными бухгалтерскими формами.')}</p></section>}
      </>}
    </PageState></ErrorBoundary><footer className="page-footer"><span>{t('Faiza Cash · Кассовый учёт ООО «Фаиза»')}</span><span>{t('Учебный проект')}</span></footer></div></main>
    {modal?.kind==='password'?<Dialog title={t('Смена пароля')} onClose={()=>setModal(null)}><PasswordForm onDone={()=>{setModal(null);setNotice(t('Пароль изменён. При следующем входе используйте новый пароль.'));}}/></Dialog>:modal?.kind==='twoFactor'?<Dialog title={t('Двухфакторный вход')} onClose={()=>setModal(null)}><TwoFactorPanel enabled={user.twoFactorEnabled} onDone={session=>{setModal(null);setUser(session?{...session.user,twoFactorSetupRequired:session.twoFactorSetupRequired}:{...user,twoFactorEnabled:true});setNotice(session?t('Двухфакторный вход отключён.'):t('Двухфакторный вход включён.'));}}/></Dialog>:modal&&<OperationDialog key={modal.key+':'+modal.kind} modal={modal} boxes={refs.boxes} currency={refs.org.currency} user={user} roles={refs.roles} busy={busy} error={formError} onClose={()=>!busy&&setModal(null)} onSave={saveModal} onModal={openModal} onDownload={(path,name)=>task(()=>download(path,name),{close:false,message:t('Файл подготовлен для скачивания'),form:true,reload:false})}/>}
  </div>;
}

