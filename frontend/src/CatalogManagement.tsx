import { useEffect, useState } from "react";

type Company = { id: string; name: string; code: string; isActive: boolean };
type Category = { id: string; parentCategoryId: string | null; code: string; name: string; isActive: boolean; childCount: number; productCount: number };
type Unit = { id: string; code: string; name: string; decimalPlaces: number; isActive: boolean };
type Product = { id: string; categoryId: string | null; unitId: string; taxProfileId: string | null; sku: string; name: string; description: string | null; productType: number; trackInventory: boolean; isActive: boolean; unitName: string; unitCode: string; primaryBarcode: string | null };
type Barcode = { id: string; barcode: string; isPrimary: boolean };
type ProductUnit = { id: string; unitId: string; code: string; name: string; conversionToBase: number; isBaseUnit: boolean; isActive: boolean };

const emptyCategory = { code: "", name: "", parentCategoryId: "" };
const emptyUnit = { code: "", name: "", decimalPlaces: 3 };
const emptyProduct = { categoryId: "", unitId: "", taxProfileId: "", sku: "", name: "", description: "", productType: 1, trackInventory: true };

export default function CatalogManagement() {
  const [companies, setCompanies] = useState<Company[]>([]);
  const [companyId, setCompanyId] = useState("");
  const [categories, setCategories] = useState<Category[]>([]);
  const [units, setUnits] = useState<Unit[]>([]);
  const [products, setProducts] = useState<Product[]>([]);
  const [categoryForm, setCategoryForm] = useState(emptyCategory);
  const [unitForm, setUnitForm] = useState(emptyUnit);
  const [productForm, setProductForm] = useState(emptyProduct);
  const [editing, setEditing] = useState<{ type: "category" | "unit" | "product"; id: string } | null>(null);
  const [selectedProduct, setSelectedProduct] = useState("");
  const [barcodes, setBarcodes] = useState<Barcode[]>([]);
  const [productUnits, setProductUnits] = useState<ProductUnit[]>([]);
  const [barcodeInput, setBarcodeInput] = useState("");
  const [alternateUnitId, setAlternateUnitId] = useState("");
  const [conversion, setConversion] = useState("1");
  const [unitFactorDraft, setUnitFactorDraft] = useState<Record<string, string>>({});
  const [search, setSearch] = useState("");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");

  const request = async <T,>(path: string, init?: RequestInit): Promise<T> => {
    const response = await fetch(path, { ...init, headers: { "Content-Type": "application/json", ...init?.headers } });
    if (!response.ok) {
      const body = await response.json().catch(() => null);
      throw new Error(body?.error ?? body?.title ?? `فشل الطلب (HTTP ${response.status})`);
    }
    return (response.status === 204 ? null : response.json()) as Promise<T>;
  };
  const base = `/api/companies/${companyId}/catalog`;

  const refreshMaster = async (id = companyId) => {
    if (!id) return;
    const root = `/api/companies/${id}/catalog`;
    const [categoryRows, unitRows, productRows] = await Promise.all([
      request<Category[]>(root + "/categories"),
      request<Unit[]>(root + "/units"),
      request<Product[]>(root + "/products")
    ]);
    setCategories(categoryRows); setUnits(unitRows); setProducts(productRows);
    if (!selectedProduct && productRows.length) setSelectedProduct(productRows[0].id);
  };
  const refreshSelected = async (productId = selectedProduct) => {
    if (!companyId || !productId) { setBarcodes([]); setProductUnits([]); return; }
    const [barcodeRows, unitRows] = await Promise.all([
      request<Barcode[]>(`${base}/products/${productId}/barcodes`),
      request<ProductUnit[]>(`${base}/products/${productId}/units`)
    ]);
    setBarcodes(barcodeRows); setProductUnits(unitRows);
  };
  const run = async (action: () => Promise<void>, message: string) => {
    setLoading(true); setError(""); setNotice("");
    try { await action(); setNotice(message); }
    catch (cause) { setError(cause instanceof Error ? cause.message : "حدث خطأ غير متوقع."); }
    finally { setLoading(false); }
  };

  useEffect(() => {
    void (async () => {
      try {
        const rows = await request<Company[]>("/api/companies");
        const active = rows.filter(x => x.isActive);
        setCompanies(active);
        if (active.length) setCompanyId(active[0].id);
      } catch (cause) { setError(cause instanceof Error ? cause.message : "تعذر تحميل الشركات."); }
    })();
  }, []);
  useEffect(() => { if (companyId) void run(() => refreshMaster(companyId), ""); }, [companyId]);
  useEffect(() => { if (companyId && selectedProduct) void refreshSelected(selectedProduct).catch(cause => setError(cause.message)); }, [companyId, selectedProduct]);

  const saveCategory = async (event: React.FormEvent) => {
    event.preventDefault();
    await run(async () => {
      const path = editing?.type === "category" ? `${base}/categories/${editing.id}` : base + "/categories";
      await request(path, { method: editing?.type === "category" ? "PUT" : "POST", body: JSON.stringify({ ...categoryForm, parentCategoryId: categoryForm.parentCategoryId || null }) });
      setCategoryForm(emptyCategory); setEditing(null); await refreshMaster();
    }, "تم حفظ التصنيف.");
  };
  const saveUnit = async (event: React.FormEvent) => {
    event.preventDefault();
    await run(async () => {
      const path = editing?.type === "unit" ? `${base}/units/${editing.id}` : base + "/units";
      await request(path, { method: editing?.type === "unit" ? "PUT" : "POST", body: JSON.stringify(unitForm) });
      setUnitForm(emptyUnit); setEditing(null); await refreshMaster();
    }, "تم حفظ الوحدة.");
  };
  const saveProduct = async (event: React.FormEvent) => {
    event.preventDefault();
    await run(async () => {
      const path = editing?.type === "product" ? `${base}/products/${editing.id}` : base + "/products";
      await request(path, { method: editing?.type === "product" ? "PUT" : "POST", body: JSON.stringify({ ...productForm, categoryId: productForm.categoryId || null, taxProfileId: productForm.taxProfileId || null, unitId: productForm.unitId }) });
      setProductForm(emptyProduct); setEditing(null); await refreshMaster();
    }, "تم حفظ المنتج.");
  };
  const deactivate = async (type: "category" | "unit" | "product", id: string) => {
    await run(async () => {
      await request(`${base}/${type === "category" ? "categories" : type === "unit" ? "units" : "products"}/${id}`, { method: "DELETE" });
      await refreshMaster();
    }, "تم إيقاف العنصر.");
  };
  const saveBarcode = async (event: React.FormEvent) => {
    event.preventDefault();
    await run(async () => {
      await request(`${base}/products/${selectedProduct}/barcodes`, { method: "POST", body: JSON.stringify({ barcode: barcodeInput, isPrimary: barcodes.length === 0 }) });
      setBarcodeInput(""); await refreshSelected();
    }, "تمت إضافة الباركود.");
  };
  const saveAlternateUnit = async (event: React.FormEvent) => {
    event.preventDefault();
    await run(async () => {
      await request(`${base}/products/${selectedProduct}/units`, { method: "POST", body: JSON.stringify({ unitId: alternateUnitId, conversionToBase: Number(conversion) }) });
      setAlternateUnitId(""); setConversion("1"); await refreshSelected();
    }, "تمت إضافة وحدة التحويل.");
  };
  const updateAlternateUnit = async (unit: ProductUnit) => {
    await run(async () => {
      await request(`${base}/products/${selectedProduct}/units/${unit.id}`, {
        method: "PUT", body: JSON.stringify({ unitId: unit.unitId, conversionToBase: Number(unitFactorDraft[unit.id] ?? unit.conversionToBase) })
      });
      await refreshSelected();
    }, "تم تحديث معامل التحويل.");
  };
  const deactivateAlternateUnit = async (unit: ProductUnit) => {
    await run(async () => {
      await request(`${base}/products/${selectedProduct}/units/${unit.id}`, { method: "DELETE" });
      await refreshSelected();
    }, "تم إيقاف وحدة التحويل.");
  };
  const deleteBarcode = async (barcode: Barcode) => {
    await run(async () => {
      await request(`${base}/products/${selectedProduct}/barcodes/${barcode.id}`, { method: "DELETE" });
      await refreshSelected();
    }, "تم حذف الباركود الإضافي.");
  };
  const filteredProducts = products.filter(p => !search || [p.sku,p.name,p.primaryBarcode ?? ""].some(x => x.toLowerCase().includes(search.toLowerCase())));

  return <section className="catalog-page">
    <section className="welcome">
      <p className="eyebrow">PHASE 02 · PRODUCT CATALOG</p>
      <h1>إدارة المنتجات والتصنيفات والوحدات والباركود</h1>
      <p className="intro">كتالوج مركزي لكل شركة: تصنيفات هرمية، وحدات بدقة عشرية، منتجات، باركود متعدد، وتحويلات وحدات مع الحفاظ على الوحدة الأساسية.</p>
      <div className="welcome-meta"><span>عزل حسب الشركة</span><span>دقة كمية 0–4 منازل</span><span>وضع التطوير فقط</span></div>
    </section>
    {error && <div className="alert error" role="alert">{error}</div>}
    {notice && <div className="alert success" role="status">{notice}</div>}
    {loading && <p className="loading">جارٍ تنفيذ العملية…</p>}
    <div className="catalog-toolbar">
      <label>الشركة<select value={companyId} onChange={e => { setCompanyId(e.target.value); setSelectedProduct(""); }}><option value="">اختر شركة</option>{companies.map(c => <option key={c.id} value={c.id}>{c.name} ({c.code})</option>)}</select></label>
      <label>بحث عن منتج<input value={search} onChange={e => setSearch(e.target.value)} placeholder="اسم المنتج أو SKU أو باركود" /></label>
    </div>
    {!companyId ? <div className="panel"><p className="empty">أنشئ شركة نشطة من شاشة إدارة الشركات أولًا.</p></div> : <>
      <div className="catalog-grid">
        <article className="panel">
          <div className="panel-heading"><div><p className="eyebrow">01 / CATEGORIES</p><h2>التصنيفات</h2></div><span>{categories.length} تصنيف</span></div>
          <form className="entry-form" onSubmit={saveCategory}>
            <h3>{editing?.type === "category" ? "تعديل التصنيف" : "إضافة تصنيف"}</h3>
            <label>الكود<input required maxLength={40} value={categoryForm.code} onChange={e => setCategoryForm({...categoryForm,code:e.target.value})}/></label>
            <label>الاسم<input required maxLength={150} value={categoryForm.name} onChange={e => setCategoryForm({...categoryForm,name:e.target.value})}/></label>
            <label>التصنيف الأب<select value={categoryForm.parentCategoryId} onChange={e => setCategoryForm({...categoryForm,parentCategoryId:e.target.value})}><option value="">بدون — تصنيف رئيسي</option>{categories.filter(c=>c.isActive&&c.id!==editing?.id).map(c=><option key={c.id} value={c.id}>{c.name}</option>)}</select></label>
            <div className="form-actions"><button disabled={loading}>{editing?.type==="category"?"حفظ التعديل":"إضافة التصنيف"}</button>{editing?.type==="category"&&<button type="button" className="secondary" onClick={()=>{setEditing(null);setCategoryForm(emptyCategory)}}>إلغاء</button>}</div>
          </form>
          <div className="records-list">{categories.map(c=><div className="record" key={c.id}><div className="record-main"><strong>{c.name}</strong><small>{c.code} · {c.parentCategoryId?"فرعي":"رئيسي"} · {c.productCount} منتج</small></div><span className={c.isActive?"state active":"state"}>{c.isActive?"نشط":"متوقف"}</span><button className="text-button" onClick={()=>{setCategoryForm({code:c.code,name:c.name,parentCategoryId:c.parentCategoryId??""});setEditing({type:"category",id:c.id})}}>تعديل</button>{c.isActive&&<button className="text-button danger" onClick={()=>void deactivate("category",c.id)}>إيقاف</button>}</div>)}</div>
        </article>
        <article className="panel">
          <div className="panel-heading"><div><p className="eyebrow">02 / UNITS</p><h2>الوحدات</h2></div><span>{units.length} وحدة</span></div>
          <form className="entry-form" onSubmit={saveUnit}>
            <h3>{editing?.type==="unit"?"تعديل الوحدة":"إضافة وحدة"}</h3>
            <label>الكود<input required maxLength={20} value={unitForm.code} onChange={e=>setUnitForm({...unitForm,code:e.target.value})}/></label>
            <label>الاسم<input required maxLength={80} value={unitForm.name} onChange={e=>setUnitForm({...unitForm,name:e.target.value})}/></label>
            <label>عدد المنازل العشرية<select value={unitForm.decimalPlaces} onChange={e=>setUnitForm({...unitForm,decimalPlaces:Number(e.target.value)})}>{[0,1,2,3,4].map(n=><option key={n} value={n}>{n}</option>)}</select></label>
            <div className="form-actions"><button disabled={loading}>{editing?.type==="unit"?"حفظ التعديل":"إضافة الوحدة"}</button>{editing?.type==="unit"&&<button type="button" className="secondary" onClick={()=>{setEditing(null);setUnitForm(emptyUnit)}}>إلغاء</button>}</div>
          </form>
          <div className="records-list">{units.map(u=><div className="record" key={u.id}><div className="record-main"><strong>{u.name}</strong><small>{u.code} · دقة {u.decimalPlaces}</small></div><span className={u.isActive?"state active":"state"}>{u.isActive?"نشطة":"متوقفة"}</span><button className="text-button" onClick={()=>{setUnitForm({code:u.code,name:u.name,decimalPlaces:u.decimalPlaces});setEditing({type:"unit",id:u.id})}}>تعديل</button>{u.isActive&&<button className="text-button danger" onClick={()=>void deactivate("unit",u.id)}>إيقاف</button>}</div>)}</div>
        </article>
      </div>
      <article className="panel catalog-products">
        <div className="panel-heading"><div><p className="eyebrow">03 / PRODUCTS</p><h2>المنتجات</h2></div><span>{filteredProducts.length} منتج</span></div>
        <form className="entry-form product-form" onSubmit={saveProduct}>
          <h3>{editing?.type==="product"?"تعديل المنتج":"إضافة منتج"}</h3>
          <label>SKU<input required maxLength={60} value={productForm.sku} onChange={e=>setProductForm({...productForm,sku:e.target.value})}/></label>
          <label>اسم المنتج<input required maxLength={200} value={productForm.name} onChange={e=>setProductForm({...productForm,name:e.target.value})}/></label>
          <label>التصنيف<select value={productForm.categoryId} onChange={e=>setProductForm({...productForm,categoryId:e.target.value})}><option value="">بدون تصنيف</option>{categories.filter(c=>c.isActive).map(c=><option key={c.id} value={c.id}>{c.name}</option>)}</select></label>
          <label>الوحدة الأساسية<select required value={productForm.unitId} onChange={e=>setProductForm({...productForm,unitId:e.target.value})}><option value="">اختر الوحدة</option>{units.filter(u=>u.isActive).map(u=><option key={u.id} value={u.id}>{u.name} ({u.code})</option>)}</select></label>
          <label>نوع المنتج<select value={productForm.productType} onChange={e=>{const productType=Number(e.target.value);setProductForm({...productForm,productType,trackInventory:productType===1})}}><option value={1}>صنف مخزني</option><option value={2}>خدمة</option><option value={3}>صنف غير مخزني</option></select></label>
          <label>الوصف<input maxLength={1000} value={productForm.description} onChange={e=>setProductForm({...productForm,description:e.target.value})}/></label>
          <label className="check-label"><input type="checkbox" checked={productForm.trackInventory} onChange={e=>setProductForm({...productForm,trackInventory:e.target.checked})}/> تتبع المخزون</label>
          <div className="form-actions"><button disabled={loading||!units.some(u=>u.isActive)}>{editing?.type==="product"?"حفظ التعديل":"إضافة المنتج"}</button>{editing?.type==="product"&&<button type="button" className="secondary" onClick={()=>{setEditing(null);setProductForm(emptyProduct)}}>إلغاء</button>}</div>
        </form>
        <div className="catalog-product-layout">
          <div className="records-list product-list">{filteredProducts.map(p=><div className={`record ${selectedProduct===p.id?"selected":""}`} key={p.id}><button className="record-main" onClick={()=>setSelectedProduct(p.id)}><strong>{p.name}</strong><small>{p.sku} · {p.unitName} · {p.primaryBarcode??"بدون باركود"}</small></button><span className={p.isActive?"state active":"state"}>{p.isActive?"نشط":"متوقف"}</span><button className="text-button" onClick={()=>{setProductForm({categoryId:p.categoryId??"",unitId:p.unitId,taxProfileId:p.taxProfileId??"",sku:p.sku,name:p.name,description:p.description??"",productType:p.productType,trackInventory:p.trackInventory});setEditing({type:"product",id:p.id})}}>تعديل</button>{p.isActive&&<button className="text-button danger" onClick={()=>void deactivate("product",p.id)}>إيقاف</button>}</div>)}</div>
          {selectedProduct&&<aside className="product-details">
            <h3>باركود ووحدات المنتج</h3>
            <form className="inline-entry" onSubmit={saveBarcode}><label>باركود جديد<input required value={barcodeInput} onChange={e=>setBarcodeInput(e.target.value)}/></label><button disabled={loading}>إضافة</button></form>
            <div className="records-list">{barcodes.map(b=><div className="record" key={b.id}><div className="record-main"><strong>{b.barcode}</strong><small>{b.isPrimary?"أساسي":"إضافي"}</small></div>{b.isPrimary?<span className="state active">أساسي</span>:<button className="text-button danger" onClick={()=>void deleteBarcode(b)}>حذف</button>}</div>)}</div>
            <form className="inline-entry" onSubmit={saveAlternateUnit}><label>وحدة بديلة<select required value={alternateUnitId} onChange={e=>setAlternateUnitId(e.target.value)}><option value="">اختر وحدة</option>{units.filter(u=>u.isActive&&!productUnits.some(pu=>pu.unitId===u.id)).map(u=><option key={u.id} value={u.id}>{u.name}</option>)}</select></label><label>كمية الوحدة الأساسية<input required type="number" min="0.000001" step="0.000001" value={conversion} onChange={e=>setConversion(e.target.value)}/></label><button disabled={loading||!alternateUnitId}>إضافة تحويل</button></form>
            <div className="records-list">{productUnits.map(u=><div className="record" key={u.id}><div className="record-main"><strong>{u.name} ({u.code})</strong><small>{u.isBaseUnit?"وحدة أساسية":`كل 1 ${u.name} = ${u.conversionToBase} ${units.find(x=>x.id===products.find(p=>p.id===selectedProduct)?.unitId)?.name??"وحدة أساسية"}`}</small></div>{!u.isBaseUnit&&<><input className="factor-edit" aria-label={`معامل تحويل ${u.name}`} type="number" min="0.000001" step="0.000001" value={unitFactorDraft[u.id]??String(u.conversionToBase)} onChange={e=>setUnitFactorDraft({...unitFactorDraft,[u.id]:e.target.value})}/><button className="text-button" onClick={()=>void updateAlternateUnit(u)}>حفظ</button><button className="text-button danger" onClick={()=>void deactivateAlternateUnit(u)}>إيقاف</button></>}</div>)}</div>
          </aside>}
        </div>
      </article>
    </>}
    <footer className="footer"><span>AHT POS · المرحلة 2 من 11</span><span>SKU والباركود فريدان داخل الشركة؛ والتحويلات لا تغيّر الوحدة الأساسية تلقائيًا.</span></footer>
  </section>;
}
