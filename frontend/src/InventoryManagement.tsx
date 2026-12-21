import { useEffect, useState } from "react";

type Company={id:string;name:string;code:string;isActive:boolean};
type Branch={id:string;name:string;code:string;isActive:boolean};
type Warehouse={id:string;name:string;code:string;branchId:string;isActive:boolean};
type Product={id:string;sku:string;name:string;unitId:string;unitName:string;isActive:boolean;trackInventory:boolean};
type ProductUnit={id:string;unitId:string;code:string;name:string;isBaseUnit:boolean;isActive:boolean};
type Balance={productId:string;sku:string;productName:string;baseUnit:string;quantityOnHand:number;averageUnitCost:number;inventoryValue:number};
type Movement={id:string;productId:string;sku:string;productName:string;movementType:number;quantityDelta:number;unitCost:number|null;sourceDocumentType:number|null;sourceDocumentId:string|null;occurredAtUtc:string};
type StockDocument={id:string;documentNo:string;documentType:number;status:number;businessDate:string;notes:string|null};
type StockTransfer={id:string;documentNo:string;fromWarehouseName:string;toWarehouseName:string;status:number};
type StockCount={id:string;documentNo:string;status:number;businessDate:string};
type CountLine={id:string;productId:string;sku:string;productName:string;baseUnit:string;systemQuantity:number;countedQuantity:number|null;variance:number|null;isCounted:boolean};

const today=()=>new Date().toISOString().slice(0,10);
export default function InventoryManagement(){
  const [companies,setCompanies]=useState<Company[]>([]);
  const [branches,setBranches]=useState<Branch[]>([]);
  const [warehouses,setWarehouses]=useState<Warehouse[]>([]);
  const [products,setProducts]=useState<Product[]>([]);
  const [documentUnits,setDocumentUnits]=useState<ProductUnit[]>([]);
  const [transferUnits,setTransferUnits]=useState<ProductUnit[]>([]);
  const [companyId,setCompanyId]=useState("");
  const [branchId,setBranchId]=useState("");
  const [warehouseId,setWarehouseId]=useState("");
  const [balances,setBalances]=useState<Balance[]>([]);
  const [movements,setMovements]=useState<Movement[]>([]);
  const [documents,setDocuments]=useState<StockDocument[]>([]);
  const [transfers,setTransfers]=useState<StockTransfer[]>([]);
  const [counts,setCounts]=useState<StockCount[]>([]);
  const [countLines,setCountLines]=useState<CountLine[]>([]);
  const [selectedCount,setSelectedCount]=useState("");
  const [activeTab,setActiveTab]=useState<"balances"|"documents"|"transfers"|"counts"|"movements">("balances");
  const [documentType,setDocumentType]=useState(1);
  const [documentNo,setDocumentNo]=useState("");
  const [documentProduct,setDocumentProduct]=useState("");
  const [documentUnit,setDocumentUnit]=useState("");
  const [documentQuantity,setDocumentQuantity]=useState("1");
  const [unitCost,setUnitCost]=useState("0");
  const [transferToWarehouse,setTransferToWarehouse]=useState("");
  const [transferNo,setTransferNo]=useState("");
  const [transferProduct,setTransferProduct]=useState("");
  const [transferUnit,setTransferUnit]=useState("");
  const [transferQuantity,setTransferQuantity]=useState("1");
  const [countNo,setCountNo]=useState("");
  const [countProduct,setCountProduct]=useState("");
  const [countDrafts,setCountDrafts]=useState<Record<string,string>>({});
  const [search,setSearch]=useState("");
  const [loading,setLoading]=useState(false);
  const [error,setError]=useState("");
  const [notice,setNotice]=useState("");

  const request=async<T,>(path:string,init?:RequestInit):Promise<T>=>{
    const response=await fetch(path,{...init,headers:{"Content-Type":"application/json",...init?.headers}});
    if(!response.ok){const body=await response.json().catch(()=>null);throw new Error(body?.error??body?.title??`فشل الطلب (HTTP ${response.status})`);}
    return (response.status===204?null:response.json()) as Promise<T>;
  };
  const catalog=companyId?`/api/companies/${companyId}/catalog`:"";
  const baseWarehouse=companyId&&branchId&&warehouseId?`/api/companies/${companyId}/branches/${branchId}/warehouses/${warehouseId}`:"";
  const refreshWarehouse=async()=>{
    if(!baseWarehouse)return;
    const [b,m,d,c]=await Promise.all([
      request<Balance[]>(baseWarehouse+"/stock-balances"),
      request<Movement[]>(baseWarehouse+"/stock-movements"),
      request<StockDocument[]>(baseWarehouse+"/stock-documents"),
      request<StockCount[]>(baseWarehouse+"/stock-counts")
    ]);
    setBalances(b);setMovements(m);setDocuments(d);setCounts(c);
  };
  const refreshTransfers=async()=>{
    if(!companyId)return;
    setTransfers(await request<StockTransfer[]>(`/api/companies/${companyId}/stock-transfers`));
  };
  const refreshCountLines=async(countId=selectedCount)=>{
    if(!baseWarehouse||!countId){setCountLines([]);return;}
    setCountLines(await request<CountLine[]>(`${baseWarehouse}/stock-counts/${countId}/lines`));
  };
  const run=async(action:()=>Promise<void>,message:string)=>{
    setLoading(true);setError("");setNotice("");
    try{await action();setNotice(message);}catch(e){setError(e instanceof Error?e.message:"حدث خطأ غير متوقع.");}finally{setLoading(false);}
  };
  useEffect(()=>{void request<Company[]>("/api/companies").then(rows=>{const active=rows.filter(x=>x.isActive);setCompanies(active);if(active.length)setCompanyId(active[0].id);}).catch(e=>setError(e.message));},[]);
  useEffect(()=>{if(!companyId)return;void Promise.all([request<Branch[]>(`/api/companies/${companyId}/branches`),request<Product[]>(`/api/companies/${companyId}/catalog/products`), ]).then(([b,p])=>{const activeBranches=b.filter(x=>x.isActive);setBranches(activeBranches);setProducts(p.filter(x=>x.isActive&&x.trackInventory));setBranchId(activeBranches[0]?.id??"");}).catch(e=>setError(e.message));},[companyId]);
  useEffect(()=>{if(!companyId||!branchId)return;void request<Warehouse[]>(`/api/companies/${companyId}/branches/${branchId}/warehouses`).then(rows=>{const active=rows.filter(x=>x.isActive);setWarehouses(active);setWarehouseId(active[0]?.id??"");}).catch(e=>setError(e.message));},[companyId,branchId]);
  useEffect(()=>{if(warehouseId)void refreshWarehouse().catch(e=>setError(e.message));},[companyId,branchId,warehouseId]);
  useEffect(()=>{if(companyId)void refreshTransfers().catch(e=>setError(e.message));},[companyId]);
  useEffect(()=>{if(selectedCount)void refreshCountLines(selectedCount).catch(e=>setError(e.message));},[selectedCount,warehouseId]);

  const loadDocumentUnits=async(productId:string)=>{const rows=await request<ProductUnit[]>(`${catalog}/products/${productId}/units`);const active=rows.filter(x=>x.isActive);setDocumentUnits(active);setDocumentUnit(active.find(x=>x.isBaseUnit)?.unitId??active[0]?.unitId??"");};
  const loadTransferUnits=async(productId:string)=>{const rows=await request<ProductUnit[]>(`${catalog}/products/${productId}/units`);const active=rows.filter(x=>x.isActive);setTransferUnits(active);setTransferUnit(active.find(x=>x.isBaseUnit)?.unitId??active[0]?.unitId??"");};
  const createDocument=async(event:React.FormEvent)=>{
    event.preventDefault();
    await run(async()=>{
      const header=await request<{id:string}>(baseWarehouse+"/stock-documents",{method:"POST",body:JSON.stringify({documentType,documentNo,businessDate:today(),occurredAtUtc:new Date().toISOString(),notes:null,idempotencyKey:crypto.randomUUID()})});
      await request(`${baseWarehouse}/stock-documents/${header.id}/lines`,{method:"POST",body:JSON.stringify({productId:documentProduct,unitId:documentUnit,quantity:Number(documentQuantity),unitCost:documentType===1?Number(unitCost):null,description:null})});
      await request(`${baseWarehouse}/stock-documents/${header.id}/post`,{method:"POST"});
      setDocumentNo("");await refreshWarehouse();
    },documentType===1?"تم ترحيل مستند الإضافة وتحديث التكلفة.":"تم ترحيل مستند الصرف وتحديث الرصيد.");
  };
  const createTransfer=async(event:React.FormEvent)=>{
    event.preventDefault();
    await run(async()=>{
      const header=await request<{id:string}>(`/api/companies/${companyId}/stock-transfers`,{method:"POST",body:JSON.stringify({fromBranchId:branchId,fromWarehouseId:warehouseId,toBranchId:branchId,toWarehouseId:transferToWarehouse,documentNo:transferNo,businessDate:today(),occurredAtUtc:new Date().toISOString(),notes:null,idempotencyKey:crypto.randomUUID()})});
      await request(`/api/companies/${companyId}/stock-transfers/${header.id}/lines`,{method:"POST",body:JSON.stringify({productId:transferProduct,unitId:transferUnit,quantity:Number(transferQuantity),description:null})});
      await request(`/api/companies/${companyId}/stock-transfers/${header.id}/post`,{method:"POST"});
      setTransferNo("");await refreshWarehouse();await refreshTransfers();
    },"تم ترحيل التحويل بين المخزنين.");
  };
  const createCount=async(event:React.FormEvent)=>{
    event.preventDefault();
    await run(async()=>{
      const header=await request<{id:string}>(baseWarehouse+"/stock-counts",{method:"POST",body:JSON.stringify({documentNo:countNo,businessDate:today(),notes:null,idempotencyKey:crypto.randomUUID()})});
      setSelectedCount(header.id);setCountNo("");await refreshWarehouse();await refreshCountLines(header.id);
    },"تم إنشاء مسودة الجرد؛ أضف الأصناف ثم قدّم الجرد.");
  };
  const addCountProduct=async(event:React.FormEvent)=>{
    event.preventDefault();
    await run(async()=>{
      await request(`${baseWarehouse}/stock-counts/${selectedCount}/lines`,{method:"POST",body:JSON.stringify({productId:countProduct})});
      setCountProduct("");await refreshCountLines();
    },"تمت إضافة المنتج إلى الجرد.");
  };
  const submitCount=async()=>{
    await run(async()=>{
      await request(`${baseWarehouse}/stock-counts/${selectedCount}/submit`,{method:"POST"});
      await refreshWarehouse();await refreshCountLines();
    },"تم تقديم الجرد وقفل المخزن مؤقتًا لحين الاعتماد أو الإلغاء.");
  };
  const saveCountLine=async(line:CountLine)=>{
    await run(async()=>{
      await request(`${baseWarehouse}/stock-counts/${selectedCount}/lines/${line.id}`,{method:"PUT",body:JSON.stringify({countedQuantity:Number(countDrafts[line.id]??line.countedQuantity??0)})});
      await refreshCountLines();
    },"تم حفظ الكمية الفعلية.");
  };
  const approveCount=async()=>{
    await run(async()=>{await request(`${baseWarehouse}/stock-counts/${selectedCount}/approve`,{method:"POST"});await refreshWarehouse();await refreshCountLines();},"تم اعتماد الجرد وتسجيل فروق التسوية.");
  };
  const cancelCount=async()=>{
    await run(async()=>{await request(`${baseWarehouse}/stock-counts/${selectedCount}`,{method:"DELETE"});setSelectedCount("");setCountLines([]);await refreshWarehouse();},"تم إلغاء الجرد وفك قفل المخزن.");
  };
  const filteredBalances=balances.filter(x=>!search||[x.sku,x.productName].some(v=>v.toLowerCase().includes(search.toLowerCase())));
  const statusLabel=(status:number)=>status===0?"مسودة":status===1?"مرحّل / مقدم":status===2?"معتمد":"ملغي";

  return <section className="inventory-page">
    <section className="welcome"><p className="eyebrow">PHASE 03 · INVENTORY</p><h1>إدارة المخزون والحركات والجرد</h1><p className="intro">إضافة وصرف وتحويل وجرد، مع تكلفة متوسطة مرجحة وسجل حركات غير قابل للتعديل بعد الترحيل.</p><div className="welcome-meta"><span>منع الرصيد السالب</span><span>متوسط تكلفة مرجح</span><span>ترحيل ذري</span></div></section>
    {error&&<div className="alert error" role="alert">{error}</div>}{notice&&<div className="alert success" role="status">{notice}</div>}{loading&&<p className="loading">جارٍ تنفيذ العملية…</p>}
    <div className="inventory-selectors">
      <label>الشركة<select value={companyId} onChange={e=>{setCompanyId(e.target.value);setBranchId("");setWarehouseId("");setSelectedCount("");setCountLines([]);}}>{companies.map(x=><option key={x.id} value={x.id}>{x.name}</option>)}</select></label>
      <label>الفرع<select value={branchId} onChange={e=>{setBranchId(e.target.value);setWarehouseId("");setSelectedCount("");setCountLines([]);}}>{branches.map(x=><option key={x.id} value={x.id}>{x.name} ({x.code})</option>)}</select></label>
      <label>المخزن<select value={warehouseId} onChange={e=>{setWarehouseId(e.target.value);setSelectedCount("");setCountLines([]);}}>{warehouses.map(x=><option key={x.id} value={x.id}>{x.name} ({x.code})</option>)}</select></label>
    </div>
    <nav className="inventory-tabs">{([["balances","الأرصدة"],["documents","إضافة وصرف"],["transfers","تحويلات"],["counts","الجرد"],["movements","سجل الحركات"]] as const).map(([key,label])=><button key={key} className={activeTab===key?"active":""} onClick={()=>setActiveTab(key)}>{label}</button>)}</nav>
    {activeTab==="balances"&&<article className="panel"><div className="panel-heading"><div><p className="eyebrow">ON-HAND</p><h2>أرصدة المخزون</h2></div><span>{filteredBalances.length} صنف</span></div><input className="inventory-search" value={search} onChange={e=>setSearch(e.target.value)} placeholder="بحث بالاسم أو SKU"/><div className="records-list">{filteredBalances.map(x=><div className="record" key={x.productId}><div className="record-main"><strong>{x.productName}</strong><small>{x.sku} · {x.baseUnit}</small></div><div className="inventory-numbers"><strong>{x.quantityOnHand}</strong><small>متوسط التكلفة {x.averageUnitCost.toFixed(4)} · القيمة {x.inventoryValue.toFixed(2)} ج.م</small></div></div>)}{!filteredBalances.length&&<p className="empty">لا توجد أرصدة مسجلة لهذا المخزن.</p>}</div></article>}
    {activeTab==="documents"&&<div className="inventory-grid"><article className="panel"><div className="panel-heading"><div><p className="eyebrow">STOCK DOCUMENT</p><h2>ترحيل إضافة أو صرف</h2></div></div><form className="entry-form" onSubmit={createDocument}><label>نوع المستند<select value={documentType} onChange={e=>setDocumentType(Number(e.target.value))}><option value={1}>إضافة مخزون</option><option value={2}>صرف مخزون</option></select></label><label>رقم المستند<input required value={documentNo} onChange={e=>setDocumentNo(e.target.value)} placeholder="RC-0001 / IS-0001"/></label><label>المنتج<select required value={documentProduct} onChange={e=>{setDocumentProduct(e.target.value);void loadDocumentUnits(e.target.value);}}><option value="">اختر المنتج</option>{products.map(p=><option key={p.id} value={p.id}>{p.name} ({p.sku})</option>)}</select></label><label>الوحدة<select required value={documentUnit} onChange={e=>setDocumentUnit(e.target.value)}><option value="">اختر الوحدة</option>{documentUnits.map(u=><option key={u.unitId} value={u.unitId}>{u.name} ({u.code})</option>)}</select></label><label>الكمية<input required type="number" min="0.0001" step="0.0001" value={documentQuantity} onChange={e=>setDocumentQuantity(e.target.value)}/></label>{documentType===1&&<label>تكلفة الوحدة بالجنيه<input required type="number" min="0" step="0.0001" value={unitCost} onChange={e=>setUnitCost(e.target.value)}/></label>}<button disabled={loading||!warehouseId}>ترحيل المستند</button></form></article><article className="panel"><div className="panel-heading"><div><p className="eyebrow">DOCUMENT HISTORY</p><h2>آخر المستندات</h2></div><span>{documents.length}</span></div><div className="records-list">{documents.map(d=><div className="record" key={d.id}><div className="record-main"><strong>{d.documentNo}</strong><small>{d.documentType===1?"إضافة":"صرف"} · {d.businessDate.slice(0,10)}</small></div><span className={d.status===1?"state active":"state"}>{statusLabel(d.status)}</span></div>)}</div></article></div>}
    {activeTab==="transfers"&&<div className="inventory-grid"><article className="panel"><div className="panel-heading"><div><p className="eyebrow">WAREHOUSE TRANSFER</p><h2>تحويل بين المخازن</h2></div></div><form className="entry-form" onSubmit={createTransfer}><label>المخزن المصدر<select value={warehouseId} disabled><option>{warehouses.find(w=>w.id===warehouseId)?.name}</option></select></label><label>المخزن المستلم<select required value={transferToWarehouse} onChange={e=>setTransferToWarehouse(e.target.value)}><option value="">اختر المخزن</option>{warehouses.filter(w=>w.id!==warehouseId).map(w=><option key={w.id} value={w.id}>{w.name}</option>)}</select></label><label>رقم التحويل<input required value={transferNo} onChange={e=>setTransferNo(e.target.value)}/></label><label>المنتج<select required value={transferProduct} onChange={e=>{setTransferProduct(e.target.value);void loadTransferUnits(e.target.value);}}><option value="">اختر المنتج</option>{products.map(p=><option key={p.id} value={p.id}>{p.name}</option>)}</select></label><label>الوحدة<select required value={transferUnit} onChange={e=>setTransferUnit(e.target.value)}>{transferUnits.map(u=><option key={u.unitId} value={u.unitId}>{u.name} ({u.code})</option>)}</select></label><label>الكمية<input required type="number" min="0.0001" step="0.0001" value={transferQuantity} onChange={e=>setTransferQuantity(e.target.value)}/></label><button disabled={loading||!transferToWarehouse}>ترحيل التحويل</button></form></article><article className="panel"><div className="panel-heading"><div><p className="eyebrow">TRANSFER HISTORY</p><h2>التحويلات</h2></div><span>{transfers.length}</span></div><div className="records-list">{transfers.map(t=><div className="record" key={t.id}><div className="record-main"><strong>{t.documentNo}</strong><small>{t.fromWarehouseName} ← {t.toWarehouseName}</small></div><span className={t.status===1?"state active":"state"}>{statusLabel(t.status)}</span></div>)}</div></article></div>}
    {activeTab==="counts"&&<div className="inventory-grid"><article className="panel"><div className="panel-heading"><div><p className="eyebrow">PHYSICAL COUNT</p><h2>إدارة الجرد</h2></div></div><form className="entry-form" onSubmit={createCount}><label>رقم الجرد<input required value={countNo} onChange={e=>setCountNo(e.target.value)}/></label><button disabled={loading}>إنشاء مسودة جرد</button></form><label>الجرد الحالي<select value={selectedCount} onChange={e=>setSelectedCount(e.target.value)}><option value="">اختر جردًا</option>{counts.map(c=><option key={c.id} value={c.id}>{c.documentNo} · {statusLabel(c.status)}</option>)}</select></label>{selectedCount&&counts.find(c=>c.id===selectedCount)?.status===0&&<><form className="inline-entry" onSubmit={addCountProduct}><label>إضافة منتج للجرد<select required value={countProduct} onChange={e=>setCountProduct(e.target.value)}><option value="">اختر المنتج</option>{products.map(p=><option key={p.id} value={p.id}>{p.name} ({p.sku})</option>)}</select></label><button disabled={loading||!countProduct}>إضافة</button></form><div className="records-list">{countLines.map(line=><div className="record" key={line.id}><div className="record-main"><strong>{line.productName}</strong><small>بانتظار تقديم الجرد</small></div></div>)}</div><button onClick={()=>void submitCount()} disabled={loading||countLines.length===0}>تقديم الجرد وتثبيت لقطة الرصيد</button></>}{selectedCount&&counts.find(c=>c.id===selectedCount)?.status===1&&<><p className="hint">المخزن مقفل مؤقتًا. أدخل الكمية الفعلية لكل صنف ثم اعتمد الجرد.</p><div className="records-list">{countLines.map(line=><div className="record count-line" key={line.id}><div className="record-main"><strong>{line.productName}</strong><small>النظام: {line.systemQuantity} {line.baseUnit} · الفرق: {line.variance??"لم يُعد بعد"}</small></div>{!line.isCounted&&<><input aria-label="الكمية الفعلية" type="number" min="0" step="0.0001" value={countDrafts[line.id]??""} onChange={e=>setCountDrafts({...countDrafts,[line.id]:e.target.value})}/><button className="text-button" onClick={()=>void saveCountLine(line)}>حفظ</button></>}</div>)}</div><div className="form-actions"><button onClick={()=>void approveCount()} disabled={loading||countLines.some(l=>!l.isCounted)}>اعتماد الجرد وترحيل الفروق</button><button className="secondary" onClick={()=>void cancelCount()} disabled={loading}>إلغاء الجرد وفك القفل</button></div></>}{selectedCount&&counts.find(c=>c.id===selectedCount)?.status===2&&<p className="hint">تم اعتماد الجرد. تم تسجيل الفروق في سجل الحركات.</p>}{selectedCount&&counts.find(c=>c.id===selectedCount)?.status===3&&<p className="hint">تم إلغاء الجرد وفك قفل المخزن.</p>}</article><article className="panel"><div className="panel-heading"><div><p className="eyebrow">COUNT HISTORY</p><h2>سجل الجرد</h2></div><span>{counts.length}</span></div><div className="records-list">{counts.map(c=><div className="record" key={c.id}><button className="record-main" onClick={()=>setSelectedCount(c.id)}><strong>{c.documentNo}</strong><small>{c.businessDate.slice(0,10)}</small></button><span className={c.status===2?"state active":"state"}>{statusLabel(c.status)}</span></div>)}</div></article></div>}
    {activeTab==="movements"&&<article className="panel"><div className="panel-heading"><div><p className="eyebrow">IMMUTABLE LEDGER</p><h2>سجل حركات المخزون</h2></div><span>{movements.length} حركة</span></div><div className="records-list">{movements.map(m=><div className="record" key={m.id}><div className="record-main"><strong>{m.productName}</strong><small>{m.sku} · {new Date(m.occurredAtUtc).toLocaleString("ar-EG")}</small></div><div className="inventory-numbers"><strong className={m.quantityDelta<0?"negative":""}>{m.quantityDelta>0?"+":""}{m.quantityDelta}</strong><small>تكلفة الوحدة {m.unitCost??0}</small></div></div>)}</div></article>}
    <footer className="footer"><span>AHT POS · المرحلة 3 من 11</span><span>المستندات المرحلة غير قابلة للتعديل؛ التصحيح بمستند عكسي أو تسوية.</span></footer>
  </section>;
}
