import { useState } from 'react'
import { NavLink, Outlet, useNavigate } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import {
  Activity,
  BarChart3,
  Bell,
  CheckCircle2,
  FileSpreadsheet,
  FileText,
  History,
  LayoutDashboard,
  Menu,
  Search,
  Settings,
  ShieldCheck,
  Sparkles,
  UploadCloud,
  X,
} from 'lucide-react'
import { api } from '../../lib/api'
import { cn } from '../../lib/utils'
import { Badge } from '../ui/primitives'

const navItems = [
  { to: '/', label: 'Overview', icon: LayoutDashboard, end: true },
  { to: '/documents', label: 'Documents', icon: FileText },
  { to: '/upload', label: 'Upload Documents', icon: UploadCloud },
  { to: '/history', label: 'Processing History', icon: History },
  { to: '/analytics', label: 'AI Analytics', icon: BarChart3 },
  { to: '/settings', label: 'Settings', icon: Settings },
]

export function AppShell() {
  const navigate = useNavigate()
  const [searchInput, setSearchInput] = useState('')
  const [mobileMenuOpen, setMobileMenuOpen] = useState(false)
  const [notifOpen, setNotifOpen] = useState(false)

  const { data: health, isError: healthError } = useQuery({
    queryKey: ['health'],
    queryFn: api.getHealth,
    refetchInterval: 15000,
  })

  const { data: summary } = useQuery({
    queryKey: ['dashboard-summary'],
    queryFn: api.getDashboardSummary,
    refetchInterval: 10000,
  })

  const attentionDocs =
    summary?.recentDocuments.filter((d) => d.status === 'NeedsReview' || d.status === 'Failed') ?? []

  const handleGlobalSearch = (e: React.FormEvent) => {
    e.preventDefault()
    const q = searchInput.trim()
    navigate(q ? `/documents?search=${encodeURIComponent(q)}` : '/documents')
  }

  return (
    <div className="min-h-screen flex bg-slate-50 text-slate-900">
      {/* Mobile Sidebar Backdrop */}
      {mobileMenuOpen && (
        <div
          className="fixed inset-0 z-40 bg-slate-900/40 lg:hidden"
          onClick={() => setMobileMenuOpen(false)}
        />
      )}

      {/* Left Sidebar */}
      <aside
        className={cn(
          'fixed inset-y-0 left-0 z-50 w-64 flex flex-col border-r border-slate-200 bg-white transition-transform lg:static lg:translate-x-0',
          mobileMenuOpen ? 'translate-x-0' : '-translate-x-full',
        )}
      >
        <div className="flex h-16 items-center justify-between border-b border-slate-100 px-5">
          <NavLink to="/" className="flex items-center gap-2.5">
            <div className="flex h-9 w-9 items-center justify-center rounded-xl bg-indigo-600 text-white shadow-xs">
              <FileSpreadsheet className="h-5 w-5" />
            </div>
            <div>
              <div className="flex items-center gap-1.5">
                <span className="text-sm font-bold tracking-tight text-slate-900">DocuFlow AI</span>
                <span className="rounded bg-indigo-50 px-1.5 py-0.5 text-[10px] font-semibold text-indigo-700">
                  v1.0
                </span>
              </div>
              <p className="text-[11px] text-slate-500">Document Intelligence</p>
            </div>
          </NavLink>
          <button
            type="button"
            onClick={() => setMobileMenuOpen(false)}
            className="rounded-md p-1 text-slate-400 hover:bg-slate-100 lg:hidden"
            aria-label="Close sidebar"
          >
            <X className="h-5 w-5" />
          </button>
        </div>

        <nav className="flex-1 space-y-1 px-3 py-4" aria-label="Main Navigation">
          {navItems.map((item) => {
            const Icon = item.icon
            return (
              <NavLink
                key={item.to}
                to={item.to}
                end={item.end}
                onClick={() => setMobileMenuOpen(false)}
                className={({ isActive }) =>
                  cn(
                    'flex items-center justify-between rounded-lg px-3 py-2.5 text-sm font-medium transition-colors',
                    isActive
                      ? 'bg-indigo-50 text-indigo-700'
                      : 'text-slate-600 hover:bg-slate-100 hover:text-slate-900',
                  )
                }
              >
                <span className="flex items-center gap-3">
                  <Icon className="h-4 w-4 shrink-0" />
                  {item.label}
                </span>
                {item.to === '/documents' && summary && summary.documentsRequiringReview > 0 && (
                  <span className="rounded-full bg-amber-100 px-2 py-0.5 text-[11px] font-semibold text-amber-800">
                    {summary.documentsRequiringReview}
                  </span>
                )}
              </NavLink>
            )
          })}
        </nav>

        {/* AI Engine & Quota Sidebar Card */}
        <div className="border-t border-slate-100 p-4">
          <div className="rounded-xl border border-slate-200 bg-slate-50 p-3.5">
            <div className="flex items-center justify-between">
              <span className="flex items-center gap-1.5 text-xs font-semibold text-slate-800">
                <Sparkles className="h-3.5 w-3.5 text-indigo-600" />
                AI Engine
              </span>
              {summary?.systemStatus.liveAiConfigured ? (
                <Badge variant="success" className="px-2 py-0 text-[10px]">
                  Live Groq
                </Badge>
              ) : (
                <Badge variant="warning" className="px-2 py-0 text-[10px]">
                  Demo Mode
                </Badge>
              )}
            </div>
            <p className="mt-1.5 truncate font-mono text-[11px] text-slate-600">
              {summary?.systemStatus.configuredModel ?? health?.model ?? 'qwen/qwen3.8-27b'}
            </p>
            {summary?.systemStatus.demoModeEnabled && (
              <div className="mt-2.5">
                <div className="flex justify-between text-[11px] text-slate-500">
                  <span>Daily Live Quota</span>
                  <span>
                    {summary.systemStatus.dailyLiveUsed} / {summary.systemStatus.dailyLiveQuota}
                  </span>
                </div>
                <div className="mt-1 h-1.5 w-full overflow-hidden rounded-full bg-slate-200">
                  <div
                    className="h-full bg-indigo-600 transition-all"
                    style={{
                      width: `${Math.min(
                        100,
                        (summary.systemStatus.dailyLiveUsed /
                          Math.max(1, summary.systemStatus.dailyLiveQuota)) *
                          100,
                      )}%`,
                    }}
                  />
                </div>
              </div>
            )}
          </div>
        </div>
      </aside>

      {/* Main Content Area */}
      <div className="flex flex-1 flex-col min-w-0">
        {/* Top Header */}
        <header className="sticky top-0 z-30 flex h-16 items-center justify-between gap-4 border-b border-slate-200 bg-white/95 px-4 backdrop-blur-xs sm:px-6">
          <div className="flex items-center gap-3 flex-1 max-w-md">
            <button
              type="button"
              onClick={() => setMobileMenuOpen(true)}
              className="rounded-lg p-2 text-slate-600 hover:bg-slate-100 lg:hidden"
              aria-label="Open sidebar"
            >
              <Menu className="h-5 w-5" />
            </button>
            <form onSubmit={handleGlobalSearch} className="relative flex-1">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
              <input
                type="search"
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
                placeholder="Search invoices, suppliers, or numbers..."
                className="h-9 w-full rounded-lg border border-slate-200 bg-slate-50 pl-9 pr-3 text-sm text-slate-900 placeholder:text-slate-400 focus:border-indigo-500 focus:bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500/20"
              />
            </form>
          </div>

          <div className="flex items-center gap-3">
            {/* Live Application Status Indicator */}
            <div
              className={cn(
                'hidden sm:flex items-center gap-2 rounded-full border px-3 py-1 text-xs font-medium',
                healthError
                  ? 'border-rose-200 bg-rose-50 text-rose-700'
                  : 'border-emerald-200 bg-emerald-50 text-emerald-700',
              )}
            >
              <Activity className="h-3.5 w-3.5" />
              <span>{healthError ? 'API Disconnected' : `API Healthy · ${health?.database ?? 'Ready'}`}</span>
            </div>

            {/* Notifications Dropdown */}
            <div className="relative">
              <button
                type="button"
                onClick={() => setNotifOpen((o) => !o)}
                className="relative flex h-9 w-9 items-center justify-center rounded-lg border border-slate-200 bg-white text-slate-600 hover:bg-slate-50 cursor-pointer"
                aria-label="Notifications"
              >
                <Bell className="h-4 w-4" />
                {attentionDocs.length > 0 && (
                  <span className="absolute -right-1 -top-1 flex h-4 min-w-4 items-center justify-center rounded-full bg-amber-500 px-1 text-[10px] font-bold text-white">
                    {attentionDocs.length}
                  </span>
                )}
              </button>

              {notifOpen && (
                <div className="absolute right-0 mt-2 w-80 rounded-xl border border-slate-200 bg-white p-3 shadow-lg z-50">
                  <div className="flex items-center justify-between border-b border-slate-100 pb-2">
                    <span className="text-xs font-semibold text-slate-900">Review Queue Alerts</span>
                    <span className="text-[11px] text-slate-500">{attentionDocs.length} item(s)</span>
                  </div>
                  {attentionDocs.length === 0 ? (
                    <div className="flex items-center gap-2 py-4 text-xs text-slate-500">
                      <CheckCircle2 className="h-4 w-4 text-emerald-600" />
                      All recent documents reconciled cleanly.
                    </div>
                  ) : (
                    <ul className="mt-2 divide-y divide-slate-100">
                      {attentionDocs.map((doc) => (
                        <li key={doc.id} className="py-2">
                          <button
                            type="button"
                            onClick={() => {
                              setNotifOpen(false)
                              navigate(`/documents/${doc.id}`)
                            }}
                            className="w-full text-left hover:bg-slate-50 rounded-md p-1.5 transition-colors cursor-pointer"
                          >
                            <p className="truncate text-xs font-medium text-slate-900">
                              {doc.originalFileName}
                            </p>
                            <p className="text-[11px] text-amber-700">
                              Status: {doc.status} ({doc.errorCount} error, {doc.warningCount} warning)
                            </p>
                          </button>
                        </li>
                      ))}
                    </ul>
                  )}
                </div>
              )}
            </div>

            {/* User / Workspace Area */}
            <div className="flex items-center gap-2.5 border-l border-slate-200 pl-3">
              <div className="flex h-8 w-8 items-center justify-center rounded-full bg-indigo-100 text-xs font-bold text-indigo-700">
                DF
              </div>
              <div className="hidden md:block">
                <p className="text-xs font-semibold text-slate-900">Finance Ops</p>
                <p className="flex items-center gap-1 text-[11px] text-slate-500">
                  <ShieldCheck className="h-3 w-3 text-indigo-600" />
                  Demo Workspace
                </p>
              </div>
            </div>
          </div>
        </header>

        {/* Page Outlet */}
        <main className="flex-1 p-4 sm:p-6 lg:p-8">
          <Outlet />
        </main>
      </div>
    </div>
  )
}
