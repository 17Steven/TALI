const KEY = "tali_app_v1";
const $ = (s, r=document) => r.querySelector(s);
const $$ = (s, r=document) => [...r.querySelectorAll(s)];
const money = n => new Intl.NumberFormat("es-CO",{style:"currency",currency:"COP",maximumFractionDigits:0}).format(Number(n||0));
const todayISO = () => new Date().toISOString().slice(0,10);
const uid = () => Date.now() + Math.floor(Math.random()*999);
const state = load();
let current = "inicio";
let searchTerm = "";
const navItems = [
  ["inicio","🏠","Inicio"],["reportes","📊","Reportes"],["productos","👜","Productos"],["clientes","👥","Clientes"],
  ["presupuestos","🧾","Presupuestos"],["pedidos","🧶","Pedidos"],["finanzas","💰","Finanzas"],["config","⚙️","Config."]
];

function seed(){
  const productos = [
    {id:1,nombre:"Mochila Aurora",categoria:"mediana",costo_produccion:85000,precio_sugerido:165000,foto_url:"",activo:true},
    {id:2,nombre:"Mini Sol",categoria:"mini",costo_produccion:52000,precio_sugerido:105000,foto_url:"",activo:true},
    {id:3,nombre:"Bolso Salvia",categoria:"grande",costo_produccion:115000,precio_sugerido:230000,foto_url:"",activo:true}
  ];
  const clientes = [
    {id:1,nombre:"María Gómez",telefono:"573001112233",notas:"Prefiere tonos pastel",fecha_alta:todayISO()},
    {id:2,nombre:"Laura Ríos",telefono:"573114445566",notas:"Cliente recurrente",fecha_alta:todayISO()}
  ];
  const pedidos = [
    {id:1,presupuesto_id:null,cliente_id:1,fecha_creacion:todayISO(),fecha_compromiso:addDays(7),estado:"EnProduccion",total:165000,anticipo:80000,saldo_pendiente:85000,items:[{producto_id:1,cantidad:1,precio_unitario:165000,costo_unitario:85000}]},
    {id:2,presupuesto_id:null,cliente_id:2,fecha_creacion:addDays(-14),fecha_compromiso:addDays(-2),estado:"Entregado",total:210000,anticipo:100000,saldo_pendiente:0,items:[{producto_id:2,cantidad:2,precio_unitario:105000,costo_unitario:52000}]}
  ];
  return {
    config:{negocio:"TALI",duena:"Tali",moneda:"COP"},
    productos, clientes,
    presupuestos:[{id:1,cliente_id:2,fecha:addDays(-3),estado:"Enviado",total:230000,margen_estimado:115000,notas:"Color terracota",items:[{producto_id:3,cantidad:1,personalizacion:"Correa ajustable",precio_unitario:230000}]}],
    pedidos,
    movimientos:[
      {id:1,tipo:"Ingreso",categoria:"Anticipo",monto:80000,fecha:todayISO(),pedido_id:1,descripcion:"Anticipo pedido #1"},
      {id:2,tipo:"Ingreso",categoria:"Venta",monto:210000,fecha:addDays(-2),pedido_id:2,descripcion:"Pago pedido #2"},
      {id:3,tipo:"Egreso",categoria:"Insumos",monto:74000,fecha:addDays(-6),pedido_id:null,descripcion:"Hilos y cierres"}
    ],
    usuarios:[{id:1,nombre:"Tali",rol:"Dueña",email:""}]
  }
}
function addDays(n){const d=new Date();d.setDate(d.getDate()+n);return d.toISOString().slice(0,10)}
function load(){try{return JSON.parse(localStorage.getItem(KEY)) || seed()}catch{return seed()}}
function save(){localStorage.setItem(KEY, JSON.stringify(state))}
function toast(msg){const el=document.createElement("div");el.className="toast";el.textContent=msg;$("#toast").append(el);setTimeout(()=>el.remove(),2600)}
function cliente(id){return state.clientes.find(x=>x.id==id)||{nombre:"Sin cliente",telefono:""}}
function producto(id){return state.productos.find(x=>x.id==id)||{nombre:"Producto eliminado",costo_produccion:0,precio_sugerido:0}}
function setView(v){current=v;render()}
function renderNav(){ $("#nav").innerHTML = navItems.map(([id,ico,txt])=>`<button class="nav-btn ${current===id?"active":""}" data-view="${id}">${ico}<span>${txt}</span></button>`).join(""); $$(".nav-btn").forEach(b=>b.onclick=()=>setView(b.dataset.view)); }
function render(){renderNav(); $("#today").textContent = new Intl.DateTimeFormat("es-CO",{weekday:"long",day:"numeric",month:"long",year:"numeric"}).format(new Date()); const names=Object.fromEntries(navItems.map(x=>[x[0],x[2]])); $("#viewTitle").textContent=names[current]; ({inicio,reportes,productos,clientes,presupuestos,pedidos,finanzas,config}[current])();}

function metrics(){
  const ingresos = state.movimientos.filter(m=>m.tipo==="Ingreso").reduce((a,m)=>a+m.monto,0);
  const egresos = state.movimientos.filter(m=>m.tipo==="Egreso").reduce((a,m)=>a+m.monto,0);
  const activos = state.pedidos.filter(p=>!["Cerrado","Cancelado","Entregado"].includes(p.estado)).length;
  const cobrar = state.pedidos.reduce((a,p)=>a+(p.saldo_pendiente||0),0);
  const completados = state.pedidos.filter(p=>["Entregado","Cerrado"].includes(p.estado));
  const ticket = completados.length ? completados.reduce((a,p)=>a+p.total,0)/completados.length : 0;
  const aceptados = state.presupuestos.filter(p=>p.estado==="Aceptado").length;
  const enviados = state.presupuestos.filter(p=>["Enviado","Aceptado","Rechazado","Vencido"].includes(p.estado)).length;
  return {saldo:ingresos-egresos, ingresos, egresos, activos, cobrar, ticket, conversion: enviados ? Math.round(aceptados/enviados*100) : 0};
}
function kpi(title,value,tag=""){return `<div class="card kpi"><div><span>${title}</span><br><b>${value}</b></div>${tag?`<em class="badge">${tag}</em>`:""}</div>`}
function inicio(){
  const m=metrics(), entregas=[...state.pedidos].filter(p=>!["Entregado","Cerrado","Cancelado"].includes(p.estado)).sort((a,b)=>a.fecha_compromiso.localeCompare(b.fecha_compromiso)).slice(0,4);
  $("#content").innerHTML = `<div class="grid cols-3">${kpi("Saldo actual",money(m.saldo),"Caja")}${kpi("Pedidos activos",m.activos,"Producción")}${kpi("Por cobrar",money(m.cobrar),"Pendiente")}</div>
  <div class="grid cols-2" style="margin-top:18px">
    <div class="card soft"><h2>Hola, ${state.config.duena || "Tali"} ✂️</h2><p>Captura productos, presupuestos y pedidos una sola vez. Los reportes se actualizan automáticamente.</p><div class="fab-menu"><button class="primary" onclick="openQuote()">Nuevo presupuesto</button><button class="secondary" onclick="openOrder()">Nuevo pedido</button><button class="secondary" onclick="openMove()">Nuevo gasto/ingreso</button></div></div>
    <div class="card"><h2>Próximas entregas</h2>${entregas.length?entregas.map(p=>rowDelivery(p)).join(""):`<div class="empty">No tienes entregas pendientes.</div>`}</div>
  </div>`;
}
function rowDelivery(p){const days=Math.ceil((new Date(p.fecha_compromiso)-new Date(todayISO()))/86400000); const cls=days<0?"red":days<=3?"amber":"green"; return `<p><span class="badge ${cls}">${days<0?"Atrasado":days+" días"}</span> Pedido #${p.id} · ${cliente(p.cliente_id).nombre} · ${p.estado}</p>`}
function table(headers, rows){return `<div class="table-wrap"><table><thead><tr>${headers.map(h=>`<th>${h}</th>`).join("")}</tr></thead><tbody>${rows.length?rows.join(""):`<tr><td colspan="${headers.length}" class="empty">Sin registros todavía.</td></tr>`}</tbody></table></div>`}
function toolbar(btn, search=true){return `<div class="toolbar">${search?`<input id="q" placeholder="Buscar..." value="${searchTerm}" oninput="searchTerm=this.value;render()">`:`<span></span>`}<button class="primary" onclick="${btn.fn}">${btn.text}</button></div>`}
function q(){return searchTerm.toLowerCase()}

function productos(){
  const rows=state.productos.filter(p=>(p.nombre+p.categoria).toLowerCase().includes(q())).map(p=>`<tr><td><b>${p.nombre}</b><br><small>${p.categoria}</small></td><td>${money(p.costo_produccion)}</td><td>${money(p.precio_sugerido)}</td><td>${money(p.precio_sugerido-p.costo_produccion)}</td><td><span class="badge ${p.activo?'green':'red'}">${p.activo?'Activo':'Inactivo'}</span></td><td class="actions"><button class="secondary" onclick="openProduct(${p.id})">Editar</button><button class="ghost danger" onclick="removeItem('productos',${p.id})">Borrar</button></td></tr>`);
  $("#content").innerHTML = toolbar({fn:"openProduct()",text:"+ Producto"}) + table(["Producto","Costo","Precio","Margen","Estado","Acciones"],rows);
}
function clientes(){
  const rows=state.clientes.filter(c=>(c.nombre+c.telefono).toLowerCase().includes(q())).map(c=>`<tr><td><b>${c.nombre}</b><br><small>${c.notas||""}</small></td><td>${c.telefono||"—"}</td><td>${c.fecha_alta}</td><td class="actions"><button class="secondary" onclick="openClient(${c.id})">Editar</button><button class="ghost danger" onclick="removeItem('clientes',${c.id})">Borrar</button></td></tr>`);
  $("#content").innerHTML = toolbar({fn:"openClient()",text:"+ Cliente"}) + table(["Cliente","WhatsApp","Alta","Acciones"],rows);
}
function presupuestos(){
  const rows=state.presupuestos.map(p=>`<tr><td>#${p.id}<br><small>${p.fecha}</small></td><td>${cliente(p.cliente_id).nombre}</td><td>${p.items.map(i=>`${producto(i.producto_id).nombre} x${i.cantidad}`).join("<br>")}</td><td>${money(p.total)}</td><td><span class="badge">${p.estado}</span></td><td class="actions"><button class="secondary" onclick="openQuote(${p.id})">Editar</button><button class="secondary" onclick="shareQuote(${p.id})">WhatsApp</button><button class="primary" onclick="acceptQuote(${p.id})">Aceptar → Pedido</button></td></tr>`);
  $("#content").innerHTML = toolbar({fn:"openQuote()",text:"+ Presupuesto"},false) + table(["No.","Cliente","Items","Total","Estado","Acciones"],rows);
}
function pedidos(){
  const rows=state.pedidos.map(p=>`<tr><td>#${p.id}<br><small>${p.fecha_creacion}</small></td><td>${cliente(p.cliente_id).nombre}</td><td>${p.fecha_compromiso}</td><td>${money(p.total)}</td><td>${money(p.saldo_pendiente)}</td><td><span class="badge ${p.estado==='Entregado'?'green':''}">${p.estado}</span></td><td class="actions"><button class="secondary" onclick="openOrder(${p.id})">Editar</button><button class="secondary" onclick="changeOrderState(${p.id})">Estado</button></td></tr>`);
  $("#content").innerHTML = toolbar({fn:"openOrder()",text:"+ Pedido"},false) + table(["No.","Cliente","Entrega","Total","Saldo","Estado","Acciones"],rows);
}
function finanzas(){
  const m=metrics();
  const rows=state.movimientos.sort((a,b)=>b.fecha.localeCompare(a.fecha)).map(x=>`<tr><td>${x.fecha}</td><td><span class="badge ${x.tipo==='Ingreso'?'green':'red'}">${x.tipo}</span></td><td>${x.categoria}</td><td>${x.descripcion||"—"}</td><td>${x.pedido_id?`#${x.pedido_id}`:"—"}</td><td>${money(x.monto)}</td><td class="actions"><button class="ghost danger" onclick="removeItem('movimientos',${x.id})">Borrar</button></td></tr>`);
  $("#content").innerHTML = `<div class="grid cols-3">${kpi("Ingresos",money(m.ingresos))}${kpi("Egresos",money(m.egresos))}${kpi("Saldo",money(m.saldo))}</div><br>${toolbar({fn:"openMove()",text:"+ Movimiento"},false)}${table(["Fecha","Tipo","Categoría","Descripción","Pedido","Monto","Acciones"],rows)}`;
}
function reportes(){
  const m=metrics(), top=topProducts(), estados=countBy(state.pedidos,p=>p.estado);
  $("#content").innerHTML = `<div class="toolbar"><div class="chips">${["Semana","Mes","Trimestre","Año"].map((x,i)=>`<button class="chip ${i===1?'active':''}">${x}</button>`).join("")}</div><button class="primary" onclick="window.print()">Exportar PDF / Imprimir</button></div>
  <div class="grid cols-4">${kpi("Ticket promedio",money(m.ticket))}${kpi("Pedidos completados",state.pedidos.filter(p=>['Entregado','Cerrado'].includes(p.estado)).length)}${kpi("Conversión",m.conversion+"%")}${kpi("Margen promedio",avgMargin()+"%")}</div>
  <div class="grid cols-2" style="margin-top:18px"><div class="card canvas-card"><h2>Ingresos vs. gastos</h2><canvas id="lineChart" width="700" height="320"></canvas></div><div class="card canvas-card"><h2>Productos más vendidos</h2><canvas id="donutChart" width="700" height="320"></canvas></div></div>
  <div class="grid cols-2" style="margin-top:18px"><div class="card"><h2>Pedidos por estado</h2>${Object.entries(estados).map(([k,v])=>`<p>${k} <progress value="${v}" max="${state.pedidos.length||1}"></progress> ${v}</p>`).join("")}</div><div class="card"><h2>Cuentas por cobrar</h2>${state.pedidos.filter(p=>p.saldo_pendiente>0).map(p=>`<p>#${p.id} · ${cliente(p.cliente_id).nombre}: <b>${money(p.saldo_pendiente)}</b></p>`).join("")||"<p>Sin saldos pendientes.</p>"}</div></div>`;
  drawLine(); drawDonut(top);
}
function config(){
  $("#content").innerHTML = `<div class="card"><h2>Configuración</h2><div class="form-grid"><label>Nombre del negocio<input id="negocio" value="${state.config.negocio}"></label><label>Nombre de saludo<input id="duena" value="${state.config.duena}"></label><label>Moneda<input id="moneda" value="${state.config.moneda}"></label></div><br><button class="primary" onclick="saveConfig()">Guardar configuración</button></div><br><div class="card"><h2>Datos</h2><p>La aplicación funciona 100% local en este navegador usando localStorage. Puedes exportar/importar backup JSON.</p></div>`;
}
function saveConfig(){state.config={negocio:$("#negocio").value,duena:$("#duena").value,moneda:$("#moneda").value};save();toast("Configuración guardada");render()}

function openModal(title, body, onSubmit){$("#modalTitle").textContent=title;$("#modalBody").innerHTML=body;$("#modal").showModal();$("#modalCancel").onclick=()=>$("#modal").close();$("#modalForm").onsubmit=e=>{e.preventDefault();onSubmit(new FormData(e.target));save();$("#modal").close();toast("Guardado correctamente");render()}}
function productOptions(sel){return state.productos.filter(p=>p.activo).map(p=>`<option value="${p.id}" ${p.id==sel?"selected":""}>${p.nombre} · ${money(p.precio_sugerido)}</option>`).join("")}
function clientOptions(sel){return state.clientes.map(c=>`<option value="${c.id}" ${c.id==sel?"selected":""}>${c.nombre}</option>`).join("")}
function openProduct(id){const p=state.productos.find(x=>x.id==id)||{id:uid(),nombre:"",categoria:"mediana",costo_produccion:0,precio_sugerido:0,foto_url:"",activo:true}; openModal(id?"Editar producto":"Nuevo producto",`<div class="form-grid"><label>Nombre<input name="nombre" required value="${p.nombre}"></label><label>Categoría<select name="categoria">${["mini","mediana","grande","especial"].map(x=>`<option ${p.categoria===x?"selected":""}>${x}</option>`)}</select></label><label>Costo producción<input name="costo_produccion" type="number" min="0" value="${p.costo_produccion}"></label><label>Precio sugerido<input name="precio_sugerido" type="number" min="0" value="${p.precio_sugerido}"></label><label class="full">Foto URL<input name="foto_url" value="${p.foto_url||""}"></label><label><input name="activo" type="checkbox" ${p.activo?"checked":""}> Activo</label></div>`, f=>upsert("productos",{id:p.id,nombre:f.get("nombre"),categoria:f.get("categoria"),costo_produccion:+f.get("costo_produccion"),precio_sugerido:+f.get("precio_sugerido"),foto_url:f.get("foto_url"),activo:!!f.get("activo")}))}
function openClient(id){const c=state.clientes.find(x=>x.id==id)||{id:uid(),nombre:"",telefono:"",notas:"",fecha_alta:todayISO()}; openModal(id?"Editar cliente":"Nuevo cliente",`<div class="form-grid"><label>Nombre<input name="nombre" required value="${c.nombre}"></label><label>WhatsApp<input name="telefono" value="${c.telefono||""}"></label><label class="full">Notas<textarea name="notas">${c.notas||""}</textarea></label></div>`, f=>upsert("clientes",{id:c.id,nombre:f.get("nombre"),telefono:f.get("telefono"),notas:f.get("notas"),fecha_alta:c.fecha_alta}))}
function openQuote(id){const p=state.presupuestos.find(x=>x.id==id)||{id:uid(),cliente_id:state.clientes[0]?.id,fecha:todayISO(),estado:"Borrador",notas:"",items:[{producto_id:state.productos[0]?.id,cantidad:1,personalizacion:"",precio_unitario:state.productos[0]?.precio_sugerido||0}]}; openModal(id?"Editar presupuesto":"Nuevo presupuesto",`<div class="form-grid"><label>Cliente<select name="cliente_id">${clientOptions(p.cliente_id)}</select></label><label>Estado<select name="estado">${["Borrador","Enviado","Aceptado","Rechazado","Vencido"].map(x=>`<option ${p.estado===x?"selected":""}>${x}</option>`)}</select></label><label>Producto<select name="producto_id" id="prodSel">${productOptions(p.items[0]?.producto_id)}</select></label><label>Cantidad<input name="cantidad" type="number" min="1" value="${p.items[0]?.cantidad||1}"></label><label>Precio unitario<input name="precio_unitario" type="number" min="0" value="${p.items[0]?.precio_unitario||0}"></label><label class="full">Personalización<textarea name="personalizacion">${p.items[0]?.personalizacion||""}</textarea></label><label class="full">Notas<textarea name="notas">${p.notas||""}</textarea></label></div>`, f=>{const prod=producto(f.get("producto_id")); const item={producto_id:+f.get("producto_id"),cantidad:+f.get("cantidad"),personalizacion:f.get("personalizacion"),precio_unitario:+f.get("precio_unitario")}; upsert("presupuestos",{id:p.id,cliente_id:+f.get("cliente_id"),fecha:p.fecha,estado:f.get("estado"),total:item.cantidad*item.precio_unitario,margen_estimado:item.cantidad*(item.precio_unitario-prod.costo_produccion),notas:f.get("notas"),items:[item]})}); $("#prodSel").onchange=e=>{$('[name=precio_unitario]').value=producto(e.target.value).precio_sugerido};}
function openOrder(id){const p=state.pedidos.find(x=>x.id==id)||{id:uid(),presupuesto_id:null,cliente_id:state.clientes[0]?.id,fecha_creacion:todayISO(),fecha_compromiso:todayISO(),estado:"Confirmado",total:0,anticipo:0,saldo_pendiente:0,items:[{producto_id:state.productos[0]?.id,cantidad:1,precio_unitario:state.productos[0]?.precio_sugerido||0,costo_unitario:state.productos[0]?.costo_produccion||0}]}; openModal(id?"Editar pedido":"Nuevo pedido",`<div class="form-grid"><label>Cliente<select name="cliente_id">${clientOptions(p.cliente_id)}</select></label><label>Fecha compromiso<input name="fecha_compromiso" type="date" value="${p.fecha_compromiso}"></label><label>Estado<select name="estado">${["Confirmado","EnProduccion","Terminado","Entregado","Cerrado","Cancelado"].map(x=>`<option ${p.estado===x?"selected":""}>${x}</option>`)}</select></label><label>Producto<select name="producto_id" id="prodSel">${productOptions(p.items[0]?.producto_id)}</select></label><label>Cantidad<input name="cantidad" type="number" min="1" value="${p.items[0]?.cantidad||1}"></label><label>Precio unitario<input name="precio_unitario" type="number" min="0" value="${p.items[0]?.precio_unitario||0}"></label><label>Anticipo<input name="anticipo" type="number" min="0" value="${p.anticipo||0}"></label></div>`, f=>{const prod=producto(f.get("producto_id")); const item={producto_id:+f.get("producto_id"),cantidad:+f.get("cantidad"),precio_unitario:+f.get("precio_unitario"),costo_unitario:prod.costo_produccion}; const total=item.cantidad*item.precio_unitario; const old=state.pedidos.find(x=>x.id===p.id); const anticipo=+f.get("anticipo"); upsert("pedidos",{...p,cliente_id:+f.get("cliente_id"),fecha_compromiso:f.get("fecha_compromiso"),estado:f.get("estado"),total,anticipo,saldo_pendiente:Math.max(0,total-anticipo),items:[item]}); if(!old && anticipo>0) addMove("Ingreso","Anticipo",anticipo,todayISO(),p.id,`Anticipo pedido #${p.id}`);}); $("#prodSel").onchange=e=>{$('[name=precio_unitario]').value=producto(e.target.value).precio_sugerido};}
function openMove(){openModal("Nuevo movimiento financiero",`<div class="form-grid"><label>Tipo<select name="tipo"><option>Ingreso</option><option>Egreso</option></select></label><label>Categoría<input name="categoria" value="Insumos"></label><label>Monto<input name="monto" type="number" min="0" required></label><label>Fecha<input name="fecha" type="date" value="${todayISO()}"></label><label class="full">Descripción<textarea name="descripcion"></textarea></label></div>`,f=>addMove(f.get("tipo"),f.get("categoria"),+f.get("monto"),f.get("fecha"),null,f.get("descripcion")))}
function upsert(coll,obj){const i=state[coll].findIndex(x=>x.id===obj.id); i>=0?state[coll][i]=obj:state[coll].push(obj)}
function removeItem(coll,id){if(confirm("¿Borrar este registro?")){state[coll]=state[coll].filter(x=>x.id!==id);save();render();toast("Registro eliminado")}}
function addMove(tipo,categoria,monto,fecha,pedido_id,descripcion){state.movimientos.push({id:uid(),tipo,categoria,monto,fecha,pedido_id,descripcion})}
function acceptQuote(id){const q=state.presupuestos.find(x=>x.id===id); if(!q)return; q.estado="Aceptado"; const items=q.items.map(i=>({...i,costo_unitario:producto(i.producto_id).costo_produccion})); state.pedidos.push({id:uid(),presupuesto_id:q.id,cliente_id:q.cliente_id,fecha_creacion:todayISO(),fecha_compromiso:todayISO(),estado:"Confirmado",total:q.total,anticipo:0,saldo_pendiente:q.total,items}); save();toast("Presupuesto convertido en pedido");setView("pedidos")}
function changeOrderState(id){const p=state.pedidos.find(x=>x.id===id); openModal("Cambiar estado",`<label>Estado<select name="estado">${["Confirmado","EnProduccion","Terminado","Entregado","Cerrado","Cancelado"].map(x=>`<option ${p.estado===x?"selected":""}>${x}</option>`)}</select></label><br><label>Registrar pago adicional<input name="pago" type="number" min="0" value="${p.estado!=='Entregado'?p.saldo_pendiente:0}"></label>`,f=>{p.estado=f.get("estado"); const pago=+f.get("pago"); if(pago>0){p.saldo_pendiente=Math.max(0,p.saldo_pendiente-pago); addMove("Ingreso",p.saldo_pendiente===0?"Venta":"Abono",pago,todayISO(),p.id,`Pago pedido #${p.id}`)} if(p.estado==="Entregado" && p.saldo_pendiente>0){addMove("Ingreso","Venta",p.saldo_pendiente,todayISO(),p.id,`Pago final pedido #${p.id}`);p.saldo_pendiente=0} })}
function shareQuote(id){const p=state.presupuestos.find(x=>x.id===id), c=cliente(p.cliente_id); const txt=`Hola ${c.nombre}, te comparto tu presupuesto TALI:%0A${p.items.map(i=>`• ${producto(i.producto_id).nombre} x${i.cantidad}: ${money(i.precio_unitario*i.cantidad)}`).join("%0A")}%0ATotal: ${money(p.total)}%0AGracias por elegir TALI ✂️`; window.open(`https://wa.me/${c.telefono}?text=${txt}`,"_blank")}
function topProducts(){const map={}; state.pedidos.filter(p=>["Entregado","Cerrado"].includes(p.estado)).forEach(p=>p.items.forEach(i=>map[producto(i.producto_id).nombre]=(map[producto(i.producto_id).nombre]||0)+i.cantidad)); return Object.entries(map).sort((a,b)=>b[1]-a[1]).slice(0,5)}
function countBy(arr,fn){return arr.reduce((a,x)=>{const k=fn(x);a[k]=(a[k]||0)+1;return a},{})}
function avgMargin(){const ps=state.pedidos.filter(p=>["Entregado","Cerrado"].includes(p.estado)); if(!ps.length)return 0; const pct=ps.map(p=>((p.total-p.items.reduce((a,i)=>a+i.costo_unitario*i.cantidad,0))/p.total)*100); return Math.round(pct.reduce((a,b)=>a+b,0)/pct.length)}
function drawLine(){const c=$("#lineChart"),ctx=c.getContext("2d"), months=[...Array(6)].map((_,i)=>{const d=new Date();d.setMonth(d.getMonth()-5+i);return d.toISOString().slice(0,7)}), inc=months.map(m=>sumMov(m,"Ingreso")), egr=months.map(m=>sumMov(m,"Egreso")); chartLines(ctx,c,months,inc,egr)}
function sumMov(m,t){return state.movimientos.filter(x=>x.tipo===t&&x.fecha.startsWith(m)).reduce((a,x)=>a+x.monto,0)}
function chartLines(ctx,c,labels,a,b){ctx.clearRect(0,0,c.width,c.height); const max=Math.max(...a,...b,1), pad=44, W=c.width-pad*2,H=c.height-pad*2; ctx.strokeStyle="#efe8e2";ctx.beginPath();ctx.moveTo(pad,pad);ctx.lineTo(pad,pad+H);ctx.lineTo(pad+W,pad+H);ctx.stroke(); [[a,"#7FA88F"],[b,"#D98B72"]].forEach(([data,color])=>{ctx.strokeStyle=color;ctx.lineWidth=4;ctx.beginPath();data.forEach((v,i)=>{const x=pad+i*(W/(data.length-1||1)), y=pad+H-(v/max*H); i?ctx.lineTo(x,y):ctx.moveTo(x,y)});ctx.stroke()}); ctx.fillStyle="#8C837E";labels.forEach((l,i)=>ctx.fillText(l.slice(5),pad+i*(W/(labels.length-1||1))-8,c.height-12));}
function drawDonut(data){const c=$("#donutChart"),ctx=c.getContext("2d");ctx.clearRect(0,0,c.width,c.height); const total=data.reduce((a,x)=>a+x[1],0)||1, colors=["#E8B4BC","#B9CFC0","#D98B72","#E8C07D","#7FA88F"]; let start=-Math.PI/2; data.forEach((d,i)=>{const ang=d[1]/total*Math.PI*2;ctx.beginPath();ctx.moveTo(170,150);ctx.arc(170,150,110,start,start+ang);ctx.fillStyle=colors[i];ctx.fill();start+=ang;ctx.fillRect(360,70+i*34,18,18);ctx.fillStyle="#3A3532";ctx.fillText(`${d[0]} (${d[1]})`,386,84+i*34)});ctx.globalCompositeOperation="destination-out";ctx.beginPath();ctx.arc(170,150,58,0,Math.PI*2);ctx.fill();ctx.globalCompositeOperation="source-over";}
$("#quickAddBtn").onclick=()=>{openModal("Crear rápido",`<div class="fab-menu"><button type="button" class="primary" onclick="document.getElementById('modal').close();openQuote()">Nuevo presupuesto</button><button type="button" class="secondary" onclick="document.getElementById('modal').close();openOrder()">Nuevo pedido</button><button type="button" class="secondary" onclick="document.getElementById('modal').close();openMove()">Nuevo gasto/ingreso</button></div>`,()=>{})};
$("#backupBtn").onclick=()=>{const a=document.createElement("a");a.href=URL.createObjectURL(new Blob([JSON.stringify(state,null,2)],{type:"application/json"}));a.download=`tali-backup-${todayISO()}.json`;a.click()};
$("#importFile").onchange=e=>{const f=e.target.files[0]; if(!f)return; const r=new FileReader(); r.onload=()=>{Object.assign(state,JSON.parse(r.result));save();toast("Backup importado");render()}; r.readAsText(f)};
$("#resetDemoBtn").onclick=()=>{if(confirm("¿Restablecer datos de ejemplo?")){localStorage.removeItem(KEY);location.reload()}};
render();
