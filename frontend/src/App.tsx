import { useCallback, useEffect, useState } from "react";
import CatalogManagement from "./CatalogManagement";
import InventoryManagement from "./InventoryManagement";
import PurchasingManagement from "./PurchasingManagement";

type Company = { id: string; code: string; name: string; currencyCode: string; timeZoneId: string; isActive: boolean };
type NamedRecord = { id: string; code: string; name: string; isActive: boolean };
type AuthUser = { id: string; username: string; isStaff: boolean };

const emptyCompany = { code: "", name: "", currencyCode: "EGP", timeZoneId: "Egypt Standard Time" };
const emptyNamed = { code: "", name: "" };

export default function App() {
  const [authStatus, setAuthStatus] = useState<"checking" | "anonymous" | "authenticated">("checking");
  const [authUser, setAuthUser] = useState<AuthUser | null>(null);
  const [csrfToken, setCsrfToken] = useState("");
  const [loginUsername, setLoginUsername] = useState("");
  const [loginPassword, setLoginPassword] = useState("");
  const [loginError, setLoginError] = useState("");
  const [loginBusy, setLoginBusy] = useState(false);
  const [activeSection, setActiveSection] = useState<"structure" | "catalog" | "inventory" | "purchasing">("structure");
  const [companies, setCompanies] = useState<Company[]>([]);
  const [branches, setBranches] = useState<NamedRecord[]>([]);
  const [warehouses, setWarehouses] = useState<NamedRecord[]>([]);
  const [companyId, setCompanyId] = useState("");
  const [branchId, setBranchId] = useState("");
  const [companyForm, setCompanyForm] = useState(emptyCompany);
  const [branchForm, setBranchForm] = useState(emptyNamed);
  const [warehouseForm, setWarehouseForm] = useState(emptyNamed);
  const [editing, setEditing] = useState<{ type: "company" | "branch" | "warehouse"; id: string } | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");

  const request = useCallback(async (url: string, init?: RequestInit) => {
    const method = (init?.method ?? "GET").toUpperCase();
    const headers: Record<string, string> = { "Content-Type": "application/json", ...(init?.headers as Record<string, string> | undefined) };
    if (!["GET", "HEAD", "OPTIONS"].includes(method) && csrfToken) headers["X-CSRFToken"] = csrfToken;
    const response = await fetch(url, {
      ...init,
      credentials: "same-origin",
      headers
    });
    if (!response.ok) {
      const body = await response.json().catch(() => null);
      throw new Error(body?.detail ?? body?.error ?? body?.title ?? `تعذر تنفيذ الطلب (HTTP ${response.status})`);
    }
    if (response.status === 204) return null;
    return response.json();
  }, [csrfToken]);

  useEffect(() => {
    let active = true;
    const initializeSession = async () => {
      try {
        const csrfResponse = await fetch("/api/auth/csrf/", { credentials: "same-origin" });
        if (!csrfResponse.ok) throw new Error("تعذر تهيئة حماية الجلسة.");
        const csrfData = await csrfResponse.json() as { csrfToken: string };
        if (!active) return;
        setCsrfToken(csrfData.csrfToken);
        const meResponse = await fetch("/api/auth/me/", { credentials: "same-origin" });
        if (!active) return;
        if (meResponse.ok) {
          setAuthUser(await meResponse.json() as AuthUser);
          setAuthStatus("authenticated");
        } else if (meResponse.status === 403 || meResponse.status === 401) {
          setAuthStatus("anonymous");
        } else {
          throw new Error("تعذر التحقق من جلسة المستخدم.");
        }
      } catch (cause) {
        if (active) {
          setLoginError(cause instanceof Error ? cause.message : "تعذر الاتصال بالخادم.");
          setAuthStatus("anonymous");
        }
      }
    };
    void initializeSession();
    return () => { active = false; };
  }, []);

  const submitLogin = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setLoginBusy(true); setLoginError("");
    try {
      let token = csrfToken;
      if (!token) {
        const csrfResponse = await fetch("/api/auth/csrf/", { credentials: "same-origin" });
        if (!csrfResponse.ok) throw new Error("تعذر تهيئة حماية الجلسة.");
        token = (await csrfResponse.json() as { csrfToken: string }).csrfToken;
        setCsrfToken(token);
      }
      const response = await fetch("/api/auth/login/", {
        method: "POST",
        credentials: "same-origin",
        headers: { "Content-Type": "application/json", "X-CSRFToken": token },
        body: JSON.stringify({ username: loginUsername.trim(), password: loginPassword })
      });
      const data = await response.json().catch(() => ({})) as { detail?: string; username?: string; id?: string; isStaff?: boolean };
      if (!response.ok) throw new Error(data.detail ?? "تعذر تسجيل الدخول.");
      setAuthUser({ id: data.id ?? "", username: data.username ?? loginUsername.trim(), isStaff: Boolean(data.isStaff) });
      setLoginPassword("");
      setAuthStatus("authenticated");
    } catch (cause) {
      setLoginError(cause instanceof Error ? cause.message : "تعذر تسجيل الدخول.");
    } finally {
      setLoginBusy(false);
    }
  };

  const submitLogout = async () => {
    try {
      await request("/api/auth/logout/", { method: "POST" });
      setAuthUser(null);
      setAuthStatus("anonymous");
      setCompanies([]); setBranches([]); setWarehouses([]);
      setCompanyId(""); setBranchId("");
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "تعذر تسجيل الخروج.");
    }
  };

  const refreshCompanies = useCallback(async () => {
    const data = await request("/api/companies") as Company[];
    setCompanies(data);
    if (!data.some((item) => item.id === companyId && item.isActive)) {
      setCompanyId(data.find((item) => item.isActive)?.id ?? "");
    }
  }, [companyId, request]);

  const refreshBranches = useCallback(async () => {
    if (!companyId) { setBranches([]); setBranchId(""); return; }
    const data = await request(`/api/companies/${companyId}/branches`) as NamedRecord[];
    setBranches(data);
    if (!data.some((item) => item.id === branchId && item.isActive)) {
      setBranchId(data.find((item) => item.isActive)?.id ?? "");
    }
  }, [branchId, companyId, request]);

  const refreshWarehouses = useCallback(async () => {
    if (!companyId || !branchId) { setWarehouses([]); return; }
    const data = await request(`/api/companies/${companyId}/branches/${branchId}/warehouses`) as NamedRecord[];
    setWarehouses(data);
  }, [branchId, companyId, request]);

  const run = async (action: () => Promise<unknown>, success: string) => {
    setLoading(true); setError(""); setNotice("");
    try { await action(); setNotice(success); }
    catch (cause) { setError(cause instanceof Error ? cause.message : "حدث خطأ غير متوقع."); }
    finally { setLoading(false); }
  };

  useEffect(() => { if (authStatus === "authenticated") void run(refreshCompanies, ""); }, [authStatus, refreshCompanies]);
  useEffect(() => { if (authStatus === "authenticated") void run(refreshBranches, ""); }, [authStatus, refreshBranches]);
  useEffect(() => { if (authStatus === "authenticated") void run(refreshWarehouses, ""); }, [authStatus, refreshWarehouses]);

  const saveCompany = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const url = editing?.type === "company" ? `/api/companies/${editing.id}` : "/api/companies";
    await run(async () => {
      await request(url, { method: editing?.type === "company" ? "PUT" : "POST", body: JSON.stringify(companyForm) });
      setCompanyForm(emptyCompany); setEditing(null); await refreshCompanies();
    }, "تم حفظ بيانات الشركة.");
  };

  const saveBranch = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); if (!companyId) return;
    const url = editing?.type === "branch" ? `/api/companies/${companyId}/branches/${editing.id}` : `/api/companies/${companyId}/branches`;
    await run(async () => {
      await request(url, { method: editing?.type === "branch" ? "PUT" : "POST", body: JSON.stringify(branchForm) });
      setBranchForm(emptyNamed); setEditing(null); await refreshBranches();
    }, "تم حفظ بيانات الفرع.");
  };

  const saveWarehouse = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); if (!companyId || !branchId) return;
    const base = `/api/companies/${companyId}/branches/${branchId}/warehouses`;
    await run(async () => {
      await request(editing?.type === "warehouse" ? `${base}/${editing.id}` : base, {
        method: editing?.type === "warehouse" ? "PUT" : "POST", body: JSON.stringify(warehouseForm)
      });
      setWarehouseForm(emptyNamed); setEditing(null); await refreshWarehouses();
    }, "تم حفظ بيانات المخزن.");
  };

  const deactivate = async (type: "company" | "branch" | "warehouse", id: string) => {
    const url = type === "company" ? `/api/companies/${id}`
      : type === "branch" ? `/api/companies/${companyId}/branches/${id}`
      : `/api/companies/${companyId}/branches/${branchId}/warehouses/${id}`;
    await run(async () => {
      await request(url, { method: "DELETE" });
      if (type === "company") await refreshCompanies();
      if (type === "branch") await refreshBranches();
      if (type === "warehouse") await refreshWarehouses();
    }, "تم إيقاف العنصر دون حذف سجلاته.");
  };

  const editCompany = (item: Company) => {
    setCompanyForm({ code: item.code, name: item.name, currencyCode: item.currencyCode, timeZoneId: item.timeZoneId });
    setEditing({ type: "company", id: item.id });
  };
  const editNamed = (type: "branch" | "warehouse", item: NamedRecord) => {
    if (type === "branch") setBranchForm({ code: item.code, name: item.name });
    else setWarehouseForm({ code: item.code, name: item.name });
    setEditing({ type, id: item.id });
  };

  if (authStatus === "checking") {
    return <main className="auth-shell"><section className="auth-card"><div className="brand-mark">A</div><h1>AHT POS</h1><p>جارٍ التحقق من جلسة الدخول…</p></section></main>;
  }

  if (authStatus === "anonymous") {
    return (
      <main className="auth-shell">
        <form className="auth-card" onSubmit={submitLogin}>
          <div className="brand-mark">A</div>
          <p className="eyebrow">AHT · BUSINESS SYSTEMS</p>
          <h1>تسجيل الدخول</h1>
          <p className="auth-description">سجّل الدخول للمتابعة إلى نظام إدارة نقاط البيع.</p>
          {loginError && <div className="alert error" role="alert">{loginError}</div>}
          <label>اسم المستخدم<input autoComplete="username" required value={loginUsername} onChange={(event) => setLoginUsername(event.target.value)} /></label>
          <label>كلمة المرور<input type="password" autoComplete="current-password" required value={loginPassword} onChange={(event) => setLoginPassword(event.target.value)} /></label>
          <button className="auth-submit" type="submit" disabled={loginBusy}>{loginBusy ? "جارٍ تسجيل الدخول…" : "دخول"}</button>
        </form>
      </main>
    );
  }

  return (
    <main className="app-shell">
      <header className="topbar">
        <a className="brand" href="/" aria-label="AHT POS الرئيسية">
          <span className="brand-mark">A</span>
          <span><strong>AHT POS</strong><small>BUSINESS SYSTEMS</small></span>
        </a>
        <nav className="app-nav"><button className={activeSection === "structure" ? "active" : ""} onClick={() => setActiveSection("structure")}>الشركات والفروع</button><button className={activeSection === "catalog" ? "active" : ""} onClick={() => setActiveSection("catalog")}>المنتجات والكتالوج</button><button className={activeSection === "inventory" ? "active" : ""} onClick={() => setActiveSection("inventory")}>المخزون والجرد</button><button className={activeSection === "purchasing" ? "active" : ""} onClick={() => setActiveSection("purchasing")}>المشتريات والموردون</button></nav>
        <div className="account-tools"><span className="environment"><i /> {authUser?.username}</span><button className="logout-button" onClick={() => void submitLogout()}>تسجيل الخروج</button></div>
      </header>

      {activeSection === "structure" ? <>
      <section className="welcome">
        <p className="eyebrow">PHASE 01 · COMPANY STRUCTURE</p>
        <h1>إدارة الشركات والفروع والمخازن</h1>
        <p className="intro">إعداد الهيكل التشغيلي الذي ستعتمد عليه المنتجات والمخزون والمبيعات. يتم حفظ كل فرع ومخزن تحت الشركة المالكة له.</p>
        <div className="welcome-meta"><span>العملة الافتراضية EGP</span><span>واجهة عربية · RTL</span><span>وضع التطوير فقط</span></div>
      </section>

      {error && <div className="alert error" role="alert">{error}</div>}
      {notice && <div className="alert success" role="status">{notice}</div>}
      {loading && <p className="loading">جارٍ تنفيذ العملية…</p>}

      <section className="management-grid">
        <article className="panel">
          <div className="panel-heading"><div><p className="eyebrow">01 / TENANTS</p><h2>الشركات</h2></div><span>{companies.length} شركة</span></div>
          <form className="entry-form" onSubmit={saveCompany}>
            <h3>{editing?.type === "company" ? "تعديل الشركة" : "إضافة شركة"}</h3>
            <label>كود الشركة<input required maxLength={30} value={companyForm.code} onChange={(e) => setCompanyForm({ ...companyForm, code: e.target.value })} /></label>
            <label>اسم الشركة<input required maxLength={200} value={companyForm.name} onChange={(e) => setCompanyForm({ ...companyForm, name: e.target.value })} /></label>
            <div className="form-row">
              <label>العملة<input required maxLength={3} value={companyForm.currencyCode} onChange={(e) => setCompanyForm({ ...companyForm, currencyCode: e.target.value.toUpperCase() })} /></label>
              <label>المنطقة الزمنية<input required maxLength={100} value={companyForm.timeZoneId} onChange={(e) => setCompanyForm({ ...companyForm, timeZoneId: e.target.value })} /></label>
            </div>
            <div className="form-actions"><button disabled={loading}>{editing?.type === "company" ? "حفظ التعديل" : "إضافة الشركة"}</button>{editing?.type === "company" && <button type="button" className="secondary" onClick={() => { setEditing(null); setCompanyForm(emptyCompany); }}>إلغاء</button>}</div>
          </form>
          <div className="records-list">
            {companies.map((item) => <div className={`record ${companyId === item.id ? "selected" : ""}`} key={item.id}>
              <button className="record-main" onClick={() => { setCompanyId(item.id); setBranchId(""); }}><strong>{item.name}</strong><small>{item.code} · {item.currencyCode}</small></button>
              <span className={item.isActive ? "state active" : "state"}>{item.isActive ? "نشطة" : "متوقفة"}</span>
              <button className="text-button" onClick={() => editCompany(item)}>تعديل</button>
              {item.isActive && <button className="text-button danger" onClick={() => void deactivate("company", item.id)}>إيقاف</button>}
            </div>)}
            {companies.length === 0 && <p className="empty">لا توجد شركات بعد. أضف أول شركة للبدء.</p>}
          </div>
        </article>

        <article className="panel">
          <div className="panel-heading"><div><p className="eyebrow">02 / LOCATIONS</p><h2>الفروع</h2></div><span>{branches.length} فرع</span></div>
          <p className="context-line">الشركة المحددة: <strong>{companies.find((item) => item.id === companyId)?.name ?? "اختر شركة أولًا"}</strong></p>
          <form className="entry-form" onSubmit={saveBranch}>
            <h3>{editing?.type === "branch" ? "تعديل الفرع" : "إضافة فرع"}</h3>
            <label>كود الفرع<input required maxLength={30} value={branchForm.code} onChange={(e) => setBranchForm({ ...branchForm, code: e.target.value })} /></label>
            <label>اسم الفرع<input required maxLength={200} value={branchForm.name} onChange={(e) => setBranchForm({ ...branchForm, name: e.target.value })} /></label>
            <div className="form-actions"><button disabled={loading || !companyId}>{editing?.type === "branch" ? "حفظ التعديل" : "إضافة الفرع"}</button>{editing?.type === "branch" && <button type="button" className="secondary" onClick={() => { setEditing(null); setBranchForm(emptyNamed); }}>إلغاء</button>}</div>
          </form>
          <div className="records-list">
            {branches.map((item) => <div className={`record ${branchId === item.id ? "selected" : ""}`} key={item.id}>
              <button className="record-main" onClick={() => setBranchId(item.id)}><strong>{item.name}</strong><small>{item.code}</small></button>
              <span className={item.isActive ? "state active" : "state"}>{item.isActive ? "نشط" : "متوقف"}</span>
              <button className="text-button" onClick={() => editNamed("branch", item)}>تعديل</button>
              {item.isActive && <button className="text-button danger" onClick={() => void deactivate("branch", item.id)}>إيقاف</button>}
            </div>)}
            {companyId && branches.length === 0 && <p className="empty">لا توجد فروع لهذه الشركة.</p>}
          </div>
        </article>

        <article className="panel panel-wide">
          <div className="panel-heading"><div><p className="eyebrow">03 / STORAGE</p><h2>المخازن</h2></div><span>{warehouses.length} مخزن</span></div>
          <p className="context-line">الفرع المحدد: <strong>{branches.find((item) => item.id === branchId)?.name ?? "اختر فرعًا أولًا"}</strong></p>
          <form className="entry-form horizontal-form" onSubmit={saveWarehouse}>
            <h3>{editing?.type === "warehouse" ? "تعديل المخزن" : "إضافة مخزن"}</h3>
            <label>كود المخزن<input required maxLength={30} value={warehouseForm.code} onChange={(e) => setWarehouseForm({ ...warehouseForm, code: e.target.value })} /></label>
            <label>اسم المخزن<input required maxLength={150} value={warehouseForm.name} onChange={(e) => setWarehouseForm({ ...warehouseForm, name: e.target.value })} /></label>
            <div className="form-actions"><button disabled={loading || !companyId || !branchId}>{editing?.type === "warehouse" ? "حفظ التعديل" : "إضافة المخزن"}</button>{editing?.type === "warehouse" && <button type="button" className="secondary" onClick={() => { setEditing(null); setWarehouseForm(emptyNamed); }}>إلغاء</button>}</div>
          </form>
          <div className="records-list">
            {warehouses.map((item) => <div className="record" key={item.id}>
              <div className="record-main"><strong>{item.name}</strong><small>{item.code}</small></div>
              <span className={item.isActive ? "state active" : "state"}>{item.isActive ? "نشط" : "متوقف"}</span>
              <button className="text-button" onClick={() => editNamed("warehouse", item)}>تعديل</button>
              {item.isActive && <button className="text-button danger" onClick={() => void deactivate("warehouse", item.id)}>إيقاف</button>}
            </div>)}
            {branchId && warehouses.length === 0 && <p className="empty">لا توجد مخازن لهذا الفرع.</p>}
          </div>
        </article>
      </section>

      <footer className="footer"><span>AHT POS · المرحلة 1 من 11</span><span>الإيقاف يحافظ على المستندات والحركات التاريخية ولا يحذف البيانات.</span></footer>
      </> : activeSection === "catalog" ? <CatalogManagement /> : activeSection === "inventory" ? <InventoryManagement /> : <PurchasingManagement />}
    </main>
  );
}
