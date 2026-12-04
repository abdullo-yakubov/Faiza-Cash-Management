import React, {forwardRef} from 'react';
import {
  Warning, ArrowFatLineUp, ArrowDownLeft as PArrowDownLeft, ArrowLeft as PArrowLeft, ArrowsLeftRight, ArrowRight as PArrowRight, ArrowUpRight as PArrowUpRight,
  Bell as PBell, Buildings, ChartLineUp, Check as PCheck, CheckCircle as PCheckCircle, CaretDown, CaretLeft, CaretRight, XCircle, SealCheck, Clock as PClock,
  Copy as PCopy, ArrowElbowDownLeft, Database as PDatabase, DownloadSimple, Eye as PEye, EyeSlash, FileText as PFileText, HandCoins as PHandCoins,
  Handshake as PHandshake, ClockCounterClockwise, Key, SquaresFour, Lifebuoy, LockKey, SignOut, Envelope, EnvelopeOpen, List, Monitor as PMonitor, Devices,
  Moon as PMoon, Plus as PPlus, Printer as PPrinter, Receipt, Scan, MagnifyingGlass, FileX, PaperPlaneTilt, GearSix, ShieldWarning, ShieldCheck as PShieldCheck,
  Question, DeviceMobile, Sun as PSun, Tag, Truck as PTruck, UsersThree, Wallet as PWallet, X as PX, Storefront as PStorefront, Translate as PTranslate,
  Coins as PCoins, CashRegister as PCashRegister
} from '@phosphor-icons/react';

// Единый набор иконок интерфейса — Phosphor Icons (MIT).
// Имена сохранены прежними, поэтому страницы импортируют иконки по смыслу, а не по библиотеке.
// Duotone — для навигации и смысловых иконок, bold — для мелких служебных значков (стрелки, галочки, крестики).
function make(Icon, weight, name) {
  const Component = forwardRef(({size = 22, strokeWidth, weight: own, ...props}, ref) => <Icon ref={ref} size={size} weight={own || weight} {...props}/>);
  Component.displayName = name;
  return Component;
}
const duo = (Icon, name) => make(Icon, 'duotone', name);
const bold = (Icon, name) => make(Icon, 'bold', name);

export const AlertTriangle = duo(Warning, 'AlertTriangle');
export const ArrowBigUpDash = bold(ArrowFatLineUp, 'ArrowBigUpDash');
export const ArrowDownLeft = bold(PArrowDownLeft, 'ArrowDownLeft');
export const ArrowLeft = bold(PArrowLeft, 'ArrowLeft');
export const ArrowLeftRight = duo(ArrowsLeftRight, 'ArrowLeftRight');
export const ArrowRight = bold(PArrowRight, 'ArrowRight');
export const ArrowUpRight = bold(PArrowUpRight, 'ArrowUpRight');
export const Bell = duo(PBell, 'Bell');
export const Building2 = duo(Buildings, 'Building2');
export const ChartNoAxesCombined = duo(ChartLineUp, 'ChartNoAxesCombined');
export const Check = bold(PCheck, 'Check');
export const CheckCircle = duo(PCheckCircle, 'CheckCircle');
export const ChevronDown = bold(CaretDown, 'ChevronDown');
export const ChevronLeft = bold(CaretLeft, 'ChevronLeft');
export const ChevronRight = bold(CaretRight, 'ChevronRight');
export const CircleX = duo(XCircle, 'CircleX');
export const ClipboardCheck = duo(SealCheck, 'ClipboardCheck');
export const Clock = duo(PClock, 'Clock');
export const Copy = duo(PCopy, 'Copy');
export const CornerDownLeft = bold(ArrowElbowDownLeft, 'CornerDownLeft');
export const Database = duo(PDatabase, 'Database');
export const Download = bold(DownloadSimple, 'Download');
export const Eye = duo(PEye, 'Eye');
export const EyeOff = duo(EyeSlash, 'EyeOff');
export const FileText = duo(PFileText, 'FileText');
export const HandCoins = duo(PHandCoins, 'HandCoins');
export const Handshake = duo(PHandshake, 'Handshake');
export const History = duo(ClockCounterClockwise, 'History');
export const KeyRound = duo(Key, 'KeyRound');
export const LayoutDashboard = duo(SquaresFour, 'LayoutDashboard');
export const LifeBuoy = duo(Lifebuoy, 'LifeBuoy');
export const LockKeyhole = duo(LockKey, 'LockKeyhole');
export const LogOut = duo(SignOut, 'LogOut');
export const Mail = duo(Envelope, 'Mail');
export const MailCheck = duo(EnvelopeOpen, 'MailCheck');
export const Menu = bold(List, 'Menu');
export const Monitor = duo(PMonitor, 'Monitor');
export const MonitorSmartphone = duo(Devices, 'MonitorSmartphone');
export const Moon = duo(PMoon, 'Moon');
export const Plus = bold(PPlus, 'Plus');
export const Printer = duo(PPrinter, 'Printer');
export const ReceiptText = duo(Receipt, 'ReceiptText');
export const ScanLine = duo(Scan, 'ScanLine');
export const Search = bold(MagnifyingGlass, 'Search');
export const SearchX = duo(FileX, 'SearchX');
export const Send = duo(PaperPlaneTilt, 'Send');
export const Settings = duo(GearSix, 'Settings');
export const ShieldAlert = duo(ShieldWarning, 'ShieldAlert');
export const ShieldCheck = duo(PShieldCheck, 'ShieldCheck');
export const ShieldQuestion = duo(Question, 'ShieldQuestion');
export const Smartphone = duo(DeviceMobile, 'Smartphone');
export const Sun = duo(PSun, 'Sun');
export const Tags = duo(Tag, 'Tags');
export const Truck = duo(PTruck, 'Truck');
export const UsersRound = duo(UsersThree, 'UsersRound');
export const Wallet = duo(PWallet, 'Wallet');
export const X = bold(PX, 'X');
export const Storefront = duo(PStorefront, 'Storefront');
export const Translate = duo(PTranslate, 'Translate');
export const Coins = duo(PCoins, 'Coins');
export const CashRegister = duo(PCashRegister, 'CashRegister');
