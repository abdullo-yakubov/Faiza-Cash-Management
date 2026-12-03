// Isolated SQL benchmark. Clones the disposable _test database, then removes only its unique _perf_ clone.
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import fs from 'node:fs';
import {spawnSync} from 'node:child_process';
import {loadConfig, pgTool} from './support/environment.mjs';

const cfg = loadConfig();
const fields = Object.fromEntries(cfg.ConnectionStrings__CashDb.split(';').filter(Boolean).map(part => {
  const at = part.indexOf('='); return [part.slice(0,at).trim().toLowerCase(),part.slice(at+1)];
}));
const source = fields.database + '_test';
const target = fields.database + '_perf_' + crypto.randomBytes(3).toString('hex');
assert.match(source,/^faiza_[a-z0-9_]+_test$/);
assert.match(target,/^faiza_[a-z0-9_]+_perf_[a-f0-9]{6}$/);
const args = ['-h',fields.host,'-p',fields.port||'5432','-U',fields.username,'-w'];
const env = {...process.env, PGPASSWORD:fields.password};
function tool(name,extra,input) {
  const r=spawnSync(pgTool(name),[...args,...extra],{env,input,encoding:'utf8',maxBuffer:8*1024*1024});
  assert.equal(r.status,0,r.stderr);
  return r.stdout.trim();
}
function sql(statement) {return tool('psql',['-X','-A','-t','-v','ON_ERROR_STOP=1','-d',target],statement);}
let created=false;
try {
  tool('createdb',['--template',source,target]); created=true;
  const box=Number(sql('SELECT "Id" FROM "Cashboxes" ORDER BY "Id" LIMIT 1'));
  assert.ok(box>0);
  const insert=(start,end)=>sql(`WITH fixture AS (SELECT (SELECT "Id" FROM "Categories" WHERE "Type"='income' LIMIT 1) AS category,
      (SELECT "Id" FROM "Users" LIMIT 1) AS actor)
    INSERT INTO "Operations" ("CashboxId","Date","Type","Status","Amount","Description","CategoryId",
      "PostingSeq","DocumentNumber","RequestKey","CreatedBy","PostedBy","PostedAt","CreatedAt","UpdatedAt","IsReversal","Version")
    SELECT ${box}, DATE '2026-12-03','income','posted',1,'perf',fixture.category,
      1000000+n,'PERF-'||n,gen_random_uuid(),fixture.actor,fixture.actor,now(),now(),now(),false,1
    FROM generate_series(${start},${end}) AS n CROSS JOIN fixture; ANALYZE "Operations";`);
  const explain=(query)=>JSON.parse(sql('EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) '+query))[0];
  const before=(o)=>`p."Date"<o."Date" OR (p."Date"=o."Date" AND (p."PostingSeq"<o."PostingSeq" OR (p."PostingSeq"=o."PostingSeq" AND p."Id"<=o."Id")))`;
  const base=`"CashboxId"=${box} AND "Status"='posted' AND "Date">=DATE '2026-12-03'`;
  const page=(offset)=>`SELECT "Id","Date","PostingSeq","Type","Amount" FROM "Operations" WHERE ${base} ORDER BY "Date","PostingSeq","Id" OFFSET ${offset} LIMIT 15`;
  const results=[];
  for(const [start,end] of [[1,10000],[10001,100000]]) {
    insert(start,end);
    const total=end, offset=total-15;
    const old=`SELECT o."Id",(SELECT coalesce(sum(CASE WHEN p."Type"='income' THEN p."Amount" ELSE -p."Amount" END),0)
      FROM "Operations" p WHERE p."CashboxId"=${box} AND p."Status"='posted' AND p."Date">=DATE '2026-12-03' AND (${before('o')})) AS balance
      FROM "Operations" o WHERE ${base.replaceAll('"','o."').replaceAll('o."CashboxId"','o."CashboxId"')} ORDER BY o."Date",o."PostingSeq",o."Id" OFFSET ${offset} LIMIT 15`;
    const optimized=`WITH page AS MATERIALIZED (${page(offset)}), first AS (SELECT * FROM page ORDER BY "Date","PostingSeq","Id" LIMIT 1),
      prior AS (SELECT coalesce(sum(CASE WHEN p."Type"='income' THEN p."Amount" ELSE -p."Amount" END),0) AS amount
        FROM "Operations" p CROSS JOIN first f WHERE p."CashboxId"=${box} AND p."Status"='posted' AND p."Date">=DATE '2026-12-03'
          AND (p."Date"<f."Date" OR (p."Date"=f."Date" AND (p."PostingSeq"<f."PostingSeq" OR (p."PostingSeq"=f."PostingSeq" AND p."Id"<f."Id")))))
      SELECT page."Id",prior.amount+sum(CASE WHEN page."Type"='income' THEN page."Amount" ELSE -page."Amount" END)
        OVER (ORDER BY page."Date",page."PostingSeq",page."Id") AS balance FROM page CROSS JOIN prior`;
    const a=explain(old), b=explain(optimized);
    const lastA=sql(`SELECT balance FROM (${old}) x ORDER BY "Id" DESC LIMIT 1`);
    const lastB=sql(`SELECT balance FROM (${optimized}) x ORDER BY "Id" DESC LIMIT 1`);
    assert.equal(lastA,lastB,'running balance changed');
    results.push({documents:total,oldMs:a['Execution Time'],optimizedMs:b['Execution Time'],oldPlan:a.Plan,
      optimizedPlan:b.Plan,lastBalance:lastA});
    console.log(`${total}: correlated ${a['Execution Time'].toFixed(1)} ms, prefix ${b['Execution Time'].toFixed(1)} ms, balance ${lastA}`);
  }
  fs.mkdirSync('.runtime',{recursive:true});
  fs.writeFileSync('.runtime/cashbook-benchmark.json',JSON.stringify(results,null,2));
} finally {
  if(created) tool('dropdb',[target]);
}
