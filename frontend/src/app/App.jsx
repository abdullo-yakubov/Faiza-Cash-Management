import React,{Suspense,lazy,useCallback,useEffect,useMemo,useRef,useState} from 'react';
import {Plus,ArrowUpRight,ArrowDownLeft,X,Check,ArrowLeftRight,Clock,LockKeyhole,Sun,Moon} from '../components/icons.jsx';
import {api,ApiError,setToken,restoreSession,download} from '../services/api.js';
import {usersPageContract} from '../services/contracts.js';
import {usePageData} from '../hooks/usePageData.js';
import {useRoute} from '../hooks/useRoute.js';
import {useWorkplaceLock} from '../hooks/useWorkplace.js';
import {operationParams} from '../utils/route.js';
import {records} from '../utils/format.js';
import {canSee,abilities,homePage,erpOnly} from './access.js';
import {RoleFocus} from '../components/RoleFocus.jsx';
import {Brand,Empty,CashCard,Field,APP_VERSION} from '../components/ui';
import {Dialog} from '../components/Dialog';
import {PageState} from '../components/PageState';
import {ErrorBoundary} from '../components/ErrorBoundary';
import {OperationDialog} from '../components/OperationDialog';
import {Sidebar,Header,LockScreen,CommandPalette,StatusPage,titles} from '../components/Shell.jsx';
import {FinanceFilters,FinanceStats,FinanceCharts} from '../components/FinancePanels';
import {OperationsTable,OperationFilters} from '../components/OperationsTable';
import {Login,PasswordChange,PasswordForm} from '../pages/Login';
import {TwoFactorPanel,TwoFactorRequired} from '../pages/TwoFactor.jsx';
import {AuditFilters} from '../components/AuditFilters';
import {OpeningBalance} from '../components/Finance.jsx';
import {t} from '../i18n/index.js';
import {Loading} from '../components/PageParts.jsx';
import {OverviewHero,PagePhoto} from '../components/Hero.jsx';
// Разделы загружаются по требованию: первый экран не ждёт кода администрирования и отчётов.
const BackupsPage=lazy(()=>import('../pages/BackupsPage.jsx').then(m=>({default:m.BackupsPage})));
const TransfersPage=lazy(()=>import('../pages/TransfersPage.jsx').then(m=>({default:m.TransfersPage})));
const DebtsPage=lazy(()=>import('../pages/DebtsPage.jsx').then(m=>({default:m.DebtsPage})));
const RepresentativesPage=lazy(()=>import('../pages/RepresentativesPage.jsx').then(m=>({default:m.RepresentativesPage})));
const DashboardPage=lazy(()=>import('../pages/DashboardPage.jsx').then(m=>({default:m.DashboardPage})));
const BranchesPage=lazy(()=>import('../pages/BranchesPage.jsx').then(m=>({default:m.BranchesPage})));
const ApprovalsPage=lazy(()=>import('../pages/ApprovalsPage.jsx').then(m=>({default:m.ApprovalsPage})));
const AuditPage=lazy(()=>import('../pages/AuditPage').then(m=>({default:m.AuditPage})));
const UsersPage=lazy(()=>import('../pages/UsersPage').then(m=>({default:m.UsersPage})));
const SecurityPage=lazy(()=>import('../pages/SecurityPage.jsx').then(m=>({default:m.SecurityPage})));
const ReportsPage=lazy(()=>import('../pages/ReportsPage').then(m=>({default:m.ReportsPage})));
const ShiftsPage=lazy(()=>import('../pages/ShiftsPage.jsx').then(m=>({default:m.ShiftsPage})));
const CompanyPage=lazy(()=>import('../pages/CompanyPage.jsx').then(m=>({default:m.CompanyPage})));
const PartnersPage=lazy(()=>import('../pages/PartnersPage.jsx').then(m=>({default:m.PartnersPage})));
const InsightsPage=lazy(()=>import('../pages/InsightsPage.jsx').then(m=>({default:m.InsightsPage})));
const enterprise=name=>lazy(()=>import('../pages/EnterprisePages.jsx').then(m=>({default:m[name]})));
const EnterprisePage={banks:enterprise('BanksPage'),budgets:enterprise('BudgetsPage'),catalog:enterprise('CatalogPage'),purchases:enterprise('PurchasesPage'),products:enterprise('ProductsPage'),stock:enterprise('StockPage'),stockdocs:enterprise('StockDocumentsPage'),warehouses:enterprise('WarehousesPage'),sales:enterprise('SalesPage'),logistics:enterprise('LogisticsPage'),marketing:enterprise('MarketingPage'),equipment:enterprise('EquipmentPage'),profiles:enterprise('PartnerProfilesPage')};

const subtitles={banks:t('Банковские счета филиалов и остатки по ним.'),budgets:t('Исполнение бюджета: план, факт и отклонение по статьям.'),catalog:t('Бренды и производители, которых представляет компания.'),purchases:t('Заказы поставщикам и их приёмка на склад.'),products:t('Каталог товаров дистрибуции.'),stock:t('Остатки по складам, резерв, товары в пути и партии.'),stockdocs:t('Приёмка, перемещение, списание и инвентаризация.'),warehouses:t('Склады филиалов и их зоны хранения.'),insights:t('Сигналы и прогнозы по проведённым данным с объяснением метода.'),overview:t('Остатки и движение наличных по проведённым документам.'),dashboard:t('Показатели по кассам, филиалам и задолженностям.'),operations:t('Черновики и проведённые кассовые документы.'),approvals:t('Двойной контроль: документы, ожидающие решения второго сотрудника.'),shifts:t('Открытие, закрытие и история кассовых смен.'),transfers:t('Перемещение наличных между кассами и филиалами.'),debts:t('Контрагенты, основания и частичные оплаты.'),branches:t('Филиалы, кассы и доступы сотрудников.'),company:t('Проверенные сведения о компании, инфраструктуре и контактах.'),partners:t('Реестр производителей, брендов, клиентов и торговых партнёров.'),representatives:t('Деньги торговых точек: от представителя до кассы.'),reports:t('Движение денег, категории и учебная кассовая книга.'),cashboxes:t('Доступные кассы и текущие остатки.'),counterparties:t('Клиенты, поставщики и сотрудники.'),categories:t('Категории прихода и расхода.'),audit:t('Кто, когда и какое действие выполнил.'),users:t('Сотрудники, роли и доступ к кассам.'),backups:t('Создание и проверка целостности копий базы данных.'),settings:t('Параметры организации.'),security:t('Двухфакторный вход, пароль, сеансы и история входов.')};
export default function App(){
  const [user,setUser]=useState(null),[boot,setBoot]=useState(true),[route,navigate]=useRoute();
  const [revision,setRevision]=useState(0),[modal,setModal]=useState(null),[busy,setBusy]=useState(false),[busyLabel,setBusyLabel]=useState(''),[formError,setFormError]=useState(''),[actionError,setActionError]=useState(''),[notice,setNotice]=useState(''),[mobile,setMobile]=useState(false),[palette,setPalette]=useState(false),[theme,setTheme]=useState(()=>localStorage.getItem('faiza-theme')||'system');
  const pending=useRef(false);
  const roles=user?.roles||[];
  const [separated,setSeparated]=useState(false);
  const can=abilities(roles,separated);
  const {admin,accountant}=can,auditAllowed=can.audit,canWrite=can.writeDocuments,canCollect=can.collect;
  const enabled=Boolean(user&&!user.mustChangePassword&&!user.twoFactorSetupRequired);
  const signIn=useCallback(()=>{setToken(null);setUser(null);setModal(null);},[]);
  const lock=useWorkplaceLock({enabled,onRevoked:signIn});
  useEffect(()=>{let active=true;restoreSession().then(u=>active&&setUser(u)).catch(()=>{}).finally(()=>active&&setBoot(false));return()=>{active=false;};},[]);
  useEffect(()=>{
    const system=window.matchMedia('(prefers-color-scheme: dark)');
    const apply=()=>{document.documentElement.dataset.theme=theme==='system'?(system.matches?'dark':'light'):theme;};
    apply();localStorage.setItem('faiza-theme',theme);
    system.addEventListener('change',apply);
    return()=>system.removeEventListener('change',apply);
  },[theme]);
  useEffect(()=>{if(!notice)return;const timer=setTimeout(()=>setNotice(''),6000);return()=>clearTimeout(timer);},[notice]);
  useEffect(()=>{setActionError('');setMobile(false);setModal(null);setPalette(false);},[route.page]);
  useEffect(()=>{
    if(!mobile)return;
    const overflow=document.body.style.overflow,previous=document.activeElement;
    document.body.style.overflow='hidden';document.querySelector('.sidebar a.active')?.focus();
    const close=e=>{if(e.key==='Escape')setMobile(false);};document.addEventListener('keydown',close);
    return()=>{document.body.style.overflow=overflow;document.removeEventListener('keydown',close);if(previous?.isConnected)previous.focus();};
  },[mobile]);
  // Горячие клавиши: Ctrl+K — поиск и команды, Ctrl+Shift+L — блокировка рабочего места.
  useEffect(()=>{
    if(!enabled||lock.locked)return;
    const key=e=>{
      if((e.ctrlKey||e.metaKey)&&!e.shiftKey&&e.key.toLowerCase()==='k'){e.preventDefault();setPalette(v=>!v);}
      if((e.ctrlKey||e.metaKey)&&e.shiftKey&&e.key.toLowerCase()==='l'&&lock.supported){e.preventDefault();lock.lock();}
    };
    document.addEventListener('keydown',key);return()=>document.removeEventListener('keydown',key);
  },[enabled,lock.locked,lock.supported,lock.lock]);
  // Незаполненный документ не теряется молча при закрытии вкладки.
  useEffect(()=>{
    if(!modal||!['operation','cashboxes','users','counterparties','categories'].includes(modal.kind))return;
    const warn=e=>{e.preventDefault();e.returnValue='';};
    window.addEventListener('beforeunload',warn);return()=>window.removeEventListener('beforeunload',warn);
  },[modal]);
  // Новый вход другого сотрудника не наследует фильтры и кассу прежнего.
  const previousUser=useRef(null);
  useEffect(()=>{if(user&&previousUser.current&&previousUser.current!==user.id)navigate({page:homePage(user.roles),box:'',q:'',index:1},{replace:true});if(user)previousUser.current=user.id;},[user?.id]);
  const refresh=()=>setRevision(v=>v+1);
  const resources=usePageData('resources:'+user?.id+':'+revision,async signal=>{
    const [boxes,categories,parties,org,roleList,access,auditOptions,representatives,security]=await Promise.all([...['/cashboxes','/categories','/counterparties','/settings','/roles'].map(path=>erpOnly(roles)&&(path==='/cashboxes'||path==='/categories')?Promise.resolve([]):api(path,{signal})),admin?api('/access',{signal}):Promise.resolve([]),auditAllowed?api('/audit/options',{signal}):Promise.resolve(null),canCollect?api('/representatives',{signal}):Promise.resolve([]),admin?api('/settings/security',{signal}).catch(()=>null):Promise.resolve(null)]);
    setSeparated(security?.separateAdminDuties===true);
    return {boxes,categories,parties,org,roles:roleList,access,auditOptions,representatives};
  },enabled&&!lock.locked);
  const refs=resources.data||{boxes:[],categories:[],parties:[],org:{name:t('ООО «Фаиза»'),currency:'TJS'},roles:[]};
  useEffect(()=>{if(resources.status==='success'&&!refs.boxes.some(b=>String(b.id)===route.box)){navigate({box:String(refs.boxes[0]?.id||''),index:1},{replace:true});}},[resources.status,resources.data,route.box,navigate]);
  const allowed=route.page!=='notfound'&&canSee(route.page,roles);
  const key=JSON.stringify({route,user:user?.id,revision,ready:resources.status});
  const page=usePageData(key,async signal=>{
    if(route.page==='notfound')throw new ApiError(t('Страница не найдена.'),404,{},'not_found_page');
    if(!allowed)throw new ApiError(t('Этот раздел недоступен для вашей роли.'),403,{},'forbidden_page');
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
    if(['dashboard','approvals','security','company','partners','insights',...Object.keys(EnterprisePage)].includes(route.page))return {};
    if(route.page==='branches')return await api('/branches',{signal});
    if(['transfers','shifts'].includes(route.page))return {boxes:refs.boxes};
    if(route.page==='debts')return {parties:refs.parties,boxes:refs.boxes};
    if(route.page==='representatives')return {users:refs.representatives,parties:refs.parties,boxes:refs.boxes};
    if(route.page==='users')return usersPageContract(await api('/users?'+new URLSearchParams({page:route.index,pageSize:15,...(route.q?{q:route.q}:{})}),{signal}));
    if(route.page==='audit'){
      const filter=new URLSearchParams({page:route.index,pageSize:15,from:route.from+'T00:00:00+05:00',to:route.to+'T23:59:59.9999999+05:00',includeTechnical:route.technical});
      for(const name of ['action','entity','userId'])if(route[name])filter.set(name,route[name]);
      return {events:await api('/audit?'+filter,{signal}),options:refs.auditOptions};
    }
    if(route.page==='backups')return await api('/backups',{signal});
    if(route.page==='settings')return refs.org;
    if(route.page==='cashboxes')return refs.boxes;
    return await api('/'+route.page+(route.q?'?q='+encodeURIComponent(route.q):''),{signal});
  },enabled&&!lock.locked&&resources.status==='success');
  const state=resources.status!=='success'?resources:page;
  const body=page.data;
  const change=useCallback((changes,options={replace:true})=>navigate(changes,options),[navigate]);
  const go=useCallback((target,extra={})=>navigate({page:target,index:1,q:'',type:'',status:'',categoryId:'',counterpartyId:'',tab:'',...extra}),[navigate]);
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
    if(m.kind==='submit'){path='/operations/'+m.row.id+'/submit';payload={expectedVersion:m.row.version};}
    if(m.kind==='resetPassword'){path='/users/'+m.row.id+'/password-reset-link';payload={password:data.password,reason:data.reason};}
    if(m.kind==='resetTwoFactor'){path='/users/'+m.row.id+'/two-factor-reset';payload={password:data.password,reason:data.reason};}
    if(m.kind==='access'){path='/access';payload={userId:data.userId,cashboxId:Number(data.cashboxId)};}
    if(m.kind==='revokeAccess'){path='/access/'+m.access.userId+'/'+m.access.cashboxId;method='DELETE';payload=undefined;}
    if(m.kind==='directoryEdit'){path='/'+m.directory+'/'+m.row.id;method='PATCH';payload={name:data.name,active:data.active==='true'};}
    if(m.kind==='editUser'){path='/users/'+m.row.id;method='PATCH';payload={fullName:data.fullName,roles:data.roles};}
    const result=await task(()=>api(path,{method,body:payload}),{close:!['operation','confirm','reverse','submit','resetPassword'].includes(m.kind),message:m.kind==='operation'?t('Черновик сохранён. Проверьте и проведите документ.'):m.kind==='confirm'?t('Документ проведён. Остаток обновлён.'):m.kind==='submit'?t('Документ отправлен на согласование.'):m.kind==='reverse'?t('Обратный черновик создан. Проведите его для изменения остатка.'):m.kind==='resetPassword'?t('Ссылка для сброса пароля создана.'):m.kind==='resetTwoFactor'?t('Двухфакторный вход сотрудника сброшен, его сеансы завершены.'):m.kind==='revokeAccess'?t('Доступ к кассе отозван.'):t('Изменения сохранены')});
    if(result&&m.kind==='resetPassword'){openModal({kind:'resetLinkResult',row:m.row,result});return;}
    if(result&&['operation','confirm','reverse','submit'].includes(m.kind)){try{openModal({kind:'details',row:await api('/operations/'+result.id),categories:refs.categories,parties:refs.parties});}catch(e){setFormError(e.message);}}
  }
  async function exportFile(format){
    const params=route.page==='operations'?operationParams(route):new URLSearchParams({cashboxId:route.box,from:route.from,to:route.to});
    if(route.page==='operations'&&!route.status)params.set('status','all');
    await task(()=>download('/reports/cash.'+format+'?'+params,'Faiza-Cash.'+format),{close:false,message:t('Файл подготовлен для скачивания'),label:t('Подготовка файла…'),form:false,reload:false});
  }
  async function addDirectory(){if(route.page==='cashboxes'){try{const [currencies,branches]=await Promise.all([api('/currencies'),api('/branches?active=true')]);openModal({kind:'cashboxes',currencies,branches});}catch(e){setActionError(e.message);}}else openModal({kind:route.page});}
  const onPage=index=>change({index});
  const resetFilters=()=>change({q:'',type:'',status:'',categoryId:'',counterpartyId:'',sort:'date_desc',index:1});
  const logout=()=>task(async()=>{try{await api('/auth/logout',{method:'POST'});}finally{lock.broadcastLogout();signIn();}},{message:'',form:false});
  const writable=resources.status==='success'&&refs.boxes.some(b=>b.active);
  const actions=useMemo(()=>[
    ...(canWrite&&writable?[{id:'act:income',label:t('Новый приход'),hint:t('Действие'),Icon:ArrowDownLeft,run:()=>{go('operations');setTimeout(()=>startOperation('income'),200);}},
      {id:'act:expense',label:t('Новый расход'),hint:t('Действие'),Icon:ArrowUpRight,run:()=>{go('operations');setTimeout(()=>startOperation('expense'),200);}},
      {id:'act:transfer',label:t('Межкассовый перевод'),hint:t('Действие'),Icon:ArrowLeftRight,run:()=>go('transfers')},
      {id:'act:shift',label:t('Открыть или закрыть смену'),hint:t('Действие'),Icon:Clock,run:()=>go('shifts')}]:[]),
    ...(lock.supported?[{id:'act:lock',label:t('Заблокировать рабочее место'),hint:'Ctrl Shift L',Icon:LockKeyhole,run:()=>lock.lock()}]:[]),
    {id:'act:theme',label:theme==='dark'?t('Светлая тема'):t('Тёмная тема'),hint:t('Оформление'),Icon:theme==='dark'?Sun:Moon,run:()=>setTheme(v=>v==='dark'?'light':'dark')}
  // eslint-disable-next-line react-hooks/exhaustive-deps
  ],[canWrite,writable,lock.supported,theme,route.box,refs.categories,refs.parties]);
  if(boot)return <div className="splash"><Brand/><span className="loader"/>{t('Восстановление сеанса…')}</div>;
  if(!user)return <Login onLogin={u=>{setUser(u);refresh();}}/>;
  if(user.mustChangePassword)return <PasswordChange onDone={()=>setUser({...user,mustChangePassword:false})}/>;
  if(user.twoFactorSetupRequired)return <TwoFactorRequired onLogout={logout} onDone={()=>setUser({...user,twoFactorSetupRequired:false,twoFactorEnabled:true})}/>;
  const currentBox=refs.boxes.find(b=>String(b.id)===route.box);
  if(lock.locked)return <LockScreen user={user} box={currentBox} lockedAt={lock.lockedAt} onUnlock={async password=>{await lock.unlock(password);refresh();}} onLogout={logout}/>;
  const errorCode=state.status==='error'?state.error?.code:'';
  const statusPage=errorCode==='forbidden_page'?403:errorCode==='not_found_page'?404:0;
  const title=route.page==='notfound'?t('Страница не найдена'):titles[route.page];
  return <div className="app-shell">
    <a className="skip-link" href="#main-title" onClick={e=>{e.preventDefault();document.getElementById('main-title')?.focus();}}>{t('Перейти к содержимому')}</a>
    <Sidebar user={user} org={refs.org} page={route.page} open={mobile} onGo={go} onClose={()=>setMobile(false)}/>
    <main><Header user={user} page={route.page} route={route} boxes={refs.boxes} theme={theme} onTheme={setTheme} onGo={go} onMenu={()=>setMobile(v=>!v)} menuOpen={mobile}
      onLock={lock.lock} lockSupported={lock.supported===true} onLogout={logout} onSearch={()=>setPalette(true)} busy={busy}/>
    <div className="content page-enter" key={route.page}>{!statusPage&&route.page==='overview'?<OverviewHero user={user} box={currentBox}>{canWrite&&<><button className="button secondary" disabled={busy||!writable} onClick={()=>startOperation('expense')}><ArrowUpRight size={18}/>{t('Новый расход')}</button><button className="button primary" disabled={busy||!writable} onClick={()=>startOperation('income')}><Plus size={18}/>{t('Новый приход')}</button></>}</OverviewHero>:<div className={'page-heading'+(route.page==='representatives'?' with-photo':'')}><div><h1 id="main-title" tabIndex={-1}>{title}</h1>{!statusPage&&<p>{subtitles[route.page]}</p>}</div><PagePhoto page={statusPage?'':route.page}/><div className="heading-actions">{!statusPage&&route.page==='operations'&&canWrite&&<><button className="button secondary" disabled={busy||!writable} onClick={()=>startOperation('expense')}><ArrowUpRight size={18}/>{t('Новый расход')}</button><button className="button primary" disabled={busy||!writable} onClick={()=>startOperation('income')}><Plus size={18}/>{t('Новый приход')}</button></>}{!statusPage&&['cashboxes','categories','counterparties','users'].includes(route.page)&&(admin||accountant&&['categories','counterparties'].includes(route.page))&&<button className="button primary" disabled={busy||resources.status!=='success'} onClick={addDirectory}><Plus size={18}/>{route.page==='users'?t('Добавить сотрудника'):route.page==='cashboxes'?t('Добавить кассу'):t('Добавить')}</button>}</div></div>}
    {!statusPage&&(route.page==='overview'||(erpOnly(roles)&&route.page===homePage(roles)))&&<RoleFocus roles={roles} onGo={go}/>}
    {actionError&&<div className="error" role="alert"><span>{actionError}</span><button className="icon-btn" title={t('Закрыть сообщение')} aria-label={t('Закрыть сообщение')} onClick={()=>setActionError('')}><X size={18}/></button></div>}
    {notice&&<div role="status" className="toast"><Check size={20}/><span>{notice}</span><button aria-label={t('Закрыть уведомление')} title={t('Закрыть уведомление')} onClick={()=>setNotice('')}><X size={18}/></button></div>}
    {busyLabel&&<div className="action-progress" role="status">{busyLabel}</div>}
    {allowed&&resources.status==='success'&&['overview','operations','reports'].includes(route.page)&&<FinanceFilters route={route} boxes={refs.boxes} onChange={change} onRefresh={refresh}/>}
    {allowed&&resources.status==='success'&&route.page==='operations'&&<section className="panel filters-panel"><div className="panel-heading"><h2>{t('Фильтры операций')}</h2></div><OperationFilters route={route} categories={refs.categories} parties={refs.parties} onChange={change} onReset={resetFilters}/></section>}
    {allowed&&resources.status==='success'&&route.page==='users'&&<div className="table-filters"><label className="search-label">{t('Поиск сотрудников')}<input value={route.q} onChange={e=>change({q:e.target.value,index:1})} placeholder={t('Имя или логин')}/></label></div>}
    {allowed&&resources.status==='success'&&['categories','counterparties'].includes(route.page)&&<div className="table-filters"><label className="search-label">{t('Поиск по названию')}<input value={route.q} onChange={e=>change({q:e.target.value,index:1})} placeholder={t('Введите название')}/></label></div>}
    {allowed&&resources.status==='success'&&route.page==='audit'&&<AuditFilters route={route} options={refs.auditOptions} onChange={change}/>}
    <ErrorBoundary resetKey={route.page+':'+revision} onRetry={refresh} onHome={()=>go(homePage(roles))}>{statusPage?<StatusPage code={statusPage} onHome={()=>go(homePage(roles))} onBack={()=>window.history.back()}/>:<PageState state={state} onRetry={refresh} onLogin={signIn}><Suspense fallback={<Loading/>}>
      {body?.emptyCashbox?<section className="panel"><Empty text={admin?t('Добавьте первую кассу в разделе «Кассы». Затем создайте категории и зарегистрируйте приход.'):t('Доступных касс нет. Попросите администратора назначить вам доступ.')}/></section>:<>
      {route.page==='dashboard'&&resources.status==='success'&&<DashboardPage onDocument={details} currency={refs.org.currency} boxes={refs.boxes} categories={refs.categories} parties={refs.parties}/>}
      {route.page==='approvals'&&body&&<ApprovalsPage route={route} onChange={change} boxes={refs.boxes} currency={refs.org.currency} onDocument={details}/>}
      {route.page==='security'&&body&&<SecurityPage user={user} onUser={setUser} onNotice={setNotice} admin={admin} auditor={roles.includes('auditor')}/>}
      {route.page==='branches'&&body&&<BranchesPage admin={admin} onChange={refresh}/>}
      {route.page==='company'&&body&&<CompanyPage/>}
      {route.page==='partners'&&body&&<PartnersPage/>}
      {route.page==='insights'&&body&&<InsightsPage onDocument={details} currency={refs.org.currency}/>}
      {EnterprisePage[route.page]&&body&&React.createElement(EnterprisePage[route.page],{roles,currency:refs.org.currency,parties:refs.parties,canManageDistribution:roles.includes('admin')||roles.includes('manager'),canManageBanks:can.financeManage,canManageTreasury:can.financeManage||roles.includes('manager')})}
      {route.page==='transfers'&&body&&<TransfersPage boxes={body.boxes} currency={refs.org.currency} admin={admin} canWrite={canWrite}/>}
      {route.page==='shifts'&&body&&<ShiftsPage boxes={body.boxes} currency={refs.org.currency} canWrite={canWrite}/>}
      {route.page==='debts'&&body&&<DebtsPage users={refs.representatives} canCancel={can.financeManage} parties={body.parties} boxes={body.boxes} currency={refs.org.currency} canWrite={canCollect}/>}
      {route.page==='representatives'&&body&&<RepresentativesPage users={body.users} parties={body.parties} boxes={body.boxes} currency={refs.org.currency} userId={user.id} canCreate={canCollect} canAccept={canWrite} canCancel={can.financeManage} canReport={auditAllowed}/>}
      {route.page==='overview'&&body&&<><FinanceStats summary={body.summary} currency={refs.org.currency}/><FinanceCharts points={body.points} distribution={body.distribution} currency={refs.org.currency}/><section className="panel"><div className="panel-heading"><div><h2>{t('Последние операции')}</h2><p>{t('Черновики не влияют на остаток.')}</p></div><button className="text-btn" onClick={()=>go('operations')}>{t('Открыть журнал')}</button></div><OperationsTable data={body.rows} currency={refs.org.currency} onDetails={details} preview/></section></>}
      {route.page==='operations'&&body&&<section className="panel"><div className="panel-heading"><h2>{t('Журнал операций')}</h2><div className="row-actions"><button className="button secondary" disabled={busy} onClick={()=>exportFile('csv')}>{t('Скачать CSV')}</button><button className="button secondary" disabled={busy} onClick={()=>exportFile('pdf')}>{t('Скачать PDF')}</button></div></div><p className="export-explanation">{t('Экспорт: все найденные записи с выбранными фильтрами, включая черновики, если они выбраны.')}</p><OperationsTable data={body.rows} currency={refs.org.currency} onDetails={details} onPage={onPage}/></section>}
      {route.page==='reports'&&body&&<ReportsPage book={body.book} points={body.points} distribution={body.distribution} currency={refs.org.currency} onPage={onPage} onExport={exportFile} onDetails={details} busy={busy}/>}
      {route.page==='cashboxes'&&body&&<div className="directory-grid">{body.map(box=><CashCard key={box.id+':'+revision} box={box} currency={refs.org.currency} onOpen={()=>go('operations',{box:String(box.id)})} onEdit={admin?()=>openModal({kind:'directoryEdit',directory:'cashboxes',row:box}):null}><OpeningBalance box={box} currency={refs.org.currency} canEdit={admin} onSaved={refresh}/></CashCard>)}{!body.length&&<section className="panel"><Empty text={t('Кассы не найдены. Администратор может добавить кассу и назначить доступ сотрудникам.')}/></section>}</div>}
      {['categories','counterparties'].includes(route.page)&&Array.isArray(body)&&<section className="panel"><div className="panel-heading"><h2>{titles[route.page]}</h2><span className="muted">{records(body.length)}</span></div><div className="table-scroll"><table><thead><tr><th>{t('Название')}</th><th>{route.page==='categories'?t('Направление'):t('Тип')}</th><th>{t('Состояние')}</th><th>{t('Действия')}</th></tr></thead><tbody>{body.map(row=><tr key={row.id}><td><strong>{row.name}</strong>{row.taxCode&&<small>{t('ИНН')} {row.taxCode}</small>}</td><td>{({income:t('Приход'),expense:t('Расход'),client:t('Клиент'),supplier:t('Поставщик'),employee:t('Сотрудник'),other:t('Прочее')})[row.type||row.kind]}</td><td><span className={'badge '+(row.active?'posted':'archived')}>{row.active?t('Активен'):t('Архив')}</span></td><td>{accountant?<button className="text-btn" onClick={()=>openModal({kind:'directoryEdit',directory:route.page,row})}>{t('Изменить')}</button>:t('Только просмотр')}</td></tr>)}</tbody></table>{!body.length&&<Empty text={t('Записи не найдены. Измените поиск или добавьте запись в справочник.')}/>}</div></section>}
      {route.page==='users'&&body&&<UsersPage data={body} user={user} boxes={refs.boxes} access={refs.access||[]} onModal={openModal} onRevoke={(assignment,userName,boxName)=>openModal({kind:'revokeAccess',access:assignment,userName,boxName})} onResetPassword={row=>openModal({kind:'resetPassword',row})} onResetTwoFactor={row=>openModal({kind:'resetTwoFactor',row})} onToggle={row=>task(()=>api('/users/'+row.id,{method:'PATCH',body:{active:!row.active}}),{form:false})} onPage={onPage}/>}
      {route.page==='audit'&&body&&<AuditPage data={body.events} options={body.options} route={route} onChange={change} onPage={onPage}/>}
      {route.page==='backups'&&body&&<BackupsPage data={body} onRefresh={refresh} busy={busy} setBusy={setBusy} setNotice={setNotice} setError={setActionError}/>}
      {route.page==='settings'&&body&&<section className="panel settings-panel"><h2>{t('Организация')}</h2><p className="muted">{t('Учёт в сомони (TJS). Часовой пояс — Душанбе (UTC+5).')}</p><form key={revision} onSubmit={e=>{e.preventDefault();const data=Object.fromEntries(new FormData(e.currentTarget));data.currency='TJS';task(()=>api('/settings',{method:'PUT',body:data}),{form:false});}}><Field label={t('Название организации *')}><input name="name" required maxLength={160} defaultValue={body.name} disabled={!admin}/></Field><Field label={t('Валюта учёта')}><input value={t('TJS — сомони')} readOnly aria-describedby="currency-hint"/></Field><p id="currency-hint" className="field-hint">{t('В проекте используется одна валюта — TJS. Изменение валюты после начала учёта запрещено.')}</p>{admin?<button className="button primary" disabled={busy}>{t('Сохранить настройки')}</button>:<p className="muted">{t('Настройки организации изменяет администратор.')}</p>}</form><hr/><h2>{t('Безопасность учётной записи')}</h2><p className="muted">{t('Пароль, двухфакторный вход, сеансы и параметры автоблокировки находятся в разделе «Безопасность».')}</p><button className="button secondary" onClick={()=>go('security')}>{t('Открыть раздел «Безопасность»')}</button><hr/><h2>{t('О системе')}</h2><p className="muted">{t('Интерфейс React передаёт запросы в API ASP.NET Core. Бизнес-правила проверяют операцию, PostgreSQL хранит документы и аудит. Учебное приложение; документы не являются официальными бухгалтерскими формами.')}</p></section>}
      </>}
    </Suspense></PageState>}</ErrorBoundary><footer className="page-footer"><span>FAIZA Distribution Company · Enterprise Management System · v{APP_VERSION}</span><span>{t('Независимый дипломный проект. Не является официальной системой компании.')}</span></footer></div></main>
    {palette&&<CommandPalette user={user} onClose={()=>setPalette(false)} onGo={go} actions={actions} onDocument={details}/>}
    {modal?.kind==='password'?<Dialog title={t('Смена пароля')} onClose={()=>setModal(null)}><PasswordForm onDone={()=>{setModal(null);setNotice(t('Пароль изменён. При следующем входе используйте новый пароль.'));}}/></Dialog>:modal?.kind==='twoFactor'?<Dialog title={t('Двухфакторный вход')} onClose={()=>setModal(null)}><TwoFactorPanel enabled={user.twoFactorEnabled} onDone={session=>{setModal(null);setUser(session?{...session.user,twoFactorSetupRequired:session.twoFactorSetupRequired}:{...user,twoFactorEnabled:true});setNotice(session?t('Двухфакторный вход отключён.'):t('Двухфакторный вход включён.'));}}/></Dialog>:modal&&<OperationDialog key={modal.key+':'+modal.kind} modal={modal} boxes={refs.boxes} currency={refs.org.currency} user={user} roles={refs.roles} financeWrite={canWrite} busy={busy} error={formError} onClose={()=>!busy&&setModal(null)} onSave={saveModal} onModal={openModal} onDownload={(path,name)=>task(()=>download(path,name),{close:false,message:t('Файл подготовлен для скачивания'),form:true,reload:false})}/>}
  </div>;
}
