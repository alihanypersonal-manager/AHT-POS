const modules = [
  { number: "01", title: "نقطة البيع", description: "شاشة الكاشير وإتمام عمليات البيع", status: "قيد التطوير" },
  { number: "02", title: "الأصناف والمخزون", description: "المنتجات والباركود وحركة المخزون", status: "قريبًا" },
  { number: "03", title: "المشتريات", description: "الموردون وفواتير الشراء", status: "قريبًا" },
  { number: "04", title: "المطاعم", description: "الطاولات والطلبات والمطبخ", status: "قريبًا" }
];

export default function App() {
  return (
    <main className="app-shell">
      <header className="topbar">
        <a className="brand" href="/" aria-label="AHT POS الرئيسية">
          <span className="brand-mark">A</span>
          <span><strong>AHT POS</strong><small>BUSINESS SYSTEMS</small></span>
        </a>
        <span className="environment"><i /> نسخة التطوير</span>
      </header>

      <section className="welcome">
        <p className="eyebrow">ALI HANY TECHNOLOGY</p>
        <h1>إدارة شغلك، من مكان واحد.</h1>
        <p className="intro">نظام نقاط بيع مرن للمحلات والمطاعم، مصمم للعمل داخل المكان حتى مع انقطاع الإنترنت.</p>
        <div className="welcome-meta">
          <span>الإصدار 0.1.0</span>
          <span>واجهة عربية · RTL</span>
          <span>Retail + Restaurant</span>
        </div>
      </section>

      <section className="modules-section" aria-labelledby="modules-title">
        <div className="section-heading">
          <div>
            <p className="eyebrow">WORKSPACE</p>
            <h2 id="modules-title">وحدات النظام</h2>
          </div>
          <span className="module-count">4 وحدات مبدئية</span>
        </div>
        <div className="module-grid">
          {modules.map((module) => (
            <article className="module-card" key={module.number}>
              <span className="module-number">{module.number}</span>
              <h3>{module.title}</h3>
              <p>{module.description}</p>
              <span className="module-status">{module.status}</span>
            </article>
          ))}
        </div>
      </section>

      <footer className="footer">
        <span>AHT POS · نظام قابل للتوسع إلى ERP</span>
        <span>يتم حفظ البيانات محليًا عند إضافة وحدة العمل دون اتصال.</span>
      </footer>
    </main>
  );
}
