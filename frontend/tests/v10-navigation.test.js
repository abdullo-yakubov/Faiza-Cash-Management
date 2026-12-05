import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import {canSee, sectionRoles} from '../src/app/access.js';
import {pages, readRoute} from '../src/utils/route.js';

// Пункты меню читаются из исходника Shell.jsx: модуль содержит JSX и не импортируется в node:test.
const shell = fs.readFileSync('src/components/Shell.jsx', 'utf8');
const menu = [...shell.slice(shell.indexOf('export const navigation'), shell.indexOf('export const titles')).matchAll(/\['(\w+)', t\(/g)].map(m => m[1]);
const v10 = ['banks', 'budgets', 'catalog', 'purchases', 'products', 'stock', 'stockdocs', 'warehouses', 'insights'];

test('every menu item has a route and a role rule, and no section is listed twice', () => {
  assert.ok(menu.length >= 28);
  assert.deepEqual(menu.filter(id => !pages.includes(id)), []);
  assert.deepEqual(menu.filter(id => !sectionRoles[id]), []);
  assert.equal(new Set(menu).size, menu.length);
  for (const id of v10) assert.equal(readRoute('#/' + id).page, id);
});

test('V10 sections repeat the server policies: cashiers do not see warehouse and bank data', () => {
  for (const id of ['banks', 'budgets', 'catalog', 'purchases', 'products', 'stock', 'stockdocs', 'warehouses']) {
    assert.equal(canSee(id, ['cashier']), false, id);
    for (const role of ['admin', 'accountant', 'manager', 'auditor']) assert.equal(canSee(id, [role]), true, id + ':' + role);
  }
  assert.equal(canSee('insights', ['cashier']), true);
});

test('the brand uses the original FAIZA logo files and marks the system as a diploma project', () => {
  const ui = fs.readFileSync('src/components/ui.jsx', 'utf8');
  for (const file of ['faiza-logo.svg', 'faiza-logo-on-dark.svg']) {
    assert.match(ui, new RegExp('/brand/' + file.replace('.', '\\.')));
    assert.ok(fs.existsSync('public/brand/' + file));
  }
  assert.match(ui, /APP_VERSION='10\.1\.1'/);
  assert.match(ui, /Независимый дипломный проект/);
});

test('motion respects prefers-reduced-motion in the brand layer', () => {
  assert.match(fs.readFileSync('src/styles/brand.css', 'utf8'), /@media \(prefers-reduced-motion: reduce\)/);
});
