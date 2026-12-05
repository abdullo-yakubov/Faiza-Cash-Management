// Проверка генератора демо-данных V8.1: два запуска подряд на <имя>_test, второй не создаёт дубликатов.
// Запуск: node tests/demo-seed.mjs (после dotnet build). Пересоздаёт схему public базы <имя>_test.
import {loadConfig,pgTool} from './support/environment.mjs';
import {spawn,spawnSync} from 'node:child_process';import fs from 'node:fs';import crypto from 'node:crypto';
const cfg=loadConfig();cfg.ConnectionStrings__CashDb=cfg.ConnectionStrings__CashDb.replace(/Database=([^;]+)/,'Database=$1_test');
Object.assign(cfg,{ASPNETCORE_URLS:'http://127.0.0.1:5081',ASPNETCORE_ENVIRONMENT:'Test',Seed__AdminPassword:crypto.randomBytes(14).toString('hex')+'Aa1',Logs__Directory:'.runtime/test-logs',Jwt__Issuer:'FaizaCash',Jwt__Audience:'FaizaCash'});
const f=Object.fromEntries(cfg.ConnectionStrings__CashDb.split(';').filter(Boolean).map(x=>x.split('=')));
const psql=s=>spawnSync(pgTool('psql'),['-h',f.Host,'-p',f.Port,'-U',f.Username,'-d',f.Database,'-w','-qtA','-v','ON_ERROR_STOP=1'],{env:{...process.env,PGPASSWORD:f.Password},input:s,encoding:'utf8'});
fs.closeSync(fs.openSync('.runtime/database-tests.lock','wx'));process.on('exit',()=>fs.rmSync('.runtime/database-tests.lock',{force:true}));
psql('DROP SCHEMA public CASCADE; CREATE SCHEMA public;');
const server=spawn("dotnet",[process.env.FAIZA_API_DLL||"backend/src/FaizaDistribution.Api/bin/Debug/net10.0/FaizaDistribution.Api.dll"],{env:{...process.env,...cfg},stdio:'ignore'});
try{
 for(let i=0;i<120;i++){try{if((await fetch('http://127.0.0.1:5081/health')).ok)break;}catch{}await new Promise(r=>setTimeout(r,250));}
 const h={'Content-Type':'application/json','X-Faiza-Request':'1'};
 const t=(await (await fetch('http://127.0.0.1:5081/api/auth/login',{method:'POST',headers:h,body:JSON.stringify({login:'admin',password:cfg.Seed__AdminPassword})})).json()).accessToken;
 const pw=crypto.randomBytes(14).toString('hex')+'Aa1';
 const r=await fetch('http://127.0.0.1:5081/api/auth/change-password',{method:'POST',headers:{...h,Authorization:'Bearer '+t},body:JSON.stringify({oldPassword:cfg.Seed__AdminPassword,newPassword:pw})});if(!r.ok)throw new Error('pw '+r.status);
 const env={...process.env,FAIZA_DEMO:'1',FAIZA_API:'http://127.0.0.1:5081',FAIZA_ADMIN_PASSWORD:pw,FAIZA_ADMIN_LOGIN:'admin'};
 for(const run of [1,2]){const s=spawnSync(process.execPath,['scripts/seed-demo-v81.mjs'],{env,encoding:'utf8',timeout:1200000});console.log('RUN',run,'exit',s.status);console.log(s.stdout.split('\n').slice(-4).join('\n'));if(s.stderr)console.log(s.stderr.slice(0,1500));}
 console.log(psql(`SELECT 'branches',count(DISTINCT "BranchId") FROM "Cashboxes" UNION ALL SELECT 'cashboxes',count(*) FROM "Cashboxes" UNION ALL SELECT 'users',count(*) FROM "Users" UNION ALL SELECT 'parties',count(*) FROM "Counterparties" UNION ALL SELECT 'posted_ops_excl_transfers',count(*) FROM "Operations" WHERE "Status"='posted' AND "TransferId" IS NULL UNION ALL SELECT 'transfers',count(*) FROM "Transfers" UNION ALL SELECT 'settlements',count(*) FROM "Settlements" UNION ALL SELECT 'shifts',count(*) FROM "Shifts" UNION ALL SELECT 'approvals',count(*) FROM "Approvals" UNION ALL SELECT 'differences',count(*) FROM "Shifts" WHERE "DifferenceStatus"<>'none' UNION ALL SELECT 'negative_balance_boxes',count(*) FROM (SELECT "CashboxId",sum(CASE WHEN "Type"='income' THEN "Amount" ELSE -"Amount" END) b FROM "Operations" WHERE "Status"='posted' GROUP BY 1) x WHERE b<0;`).stdout);
}finally{server.kill();}
