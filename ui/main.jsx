import {useState,useEffect,useMemo,useRef} from "react";
import {createRoot} from "react-dom/client";
import useEmblaCarousel from "embla-carousel-react";
import {Command} from "cmdk";
import {toast} from "sonner";
import {Bluetooth,Smartphone,Headphones,PanelsTopLeft,Minus,X,RotateCcw,RefreshCw,ChevronLeft,ChevronRight,
        Search,Check,Volume2,VolumeX,Battery,Keyboard,ArrowUpRight,SlidersHorizontal,Plus,
        CircleHelp,AudioLines,Power,Expand,SearchX,LoaderCircle} from "lucide-react";
import {Tool,Notices,Count} from "./common.jsx";
import "./common.css";
import "./assistant.css";

const bridge=window.chrome?.webview;
const root=createRoot(document.getElementById("root"));
const steps=[
  {title:"先让手机与电脑配对",icon:Bluetooth,action:"pair",label:"蓝牙设置",
   text:"打开手机蓝牙，在 Windows 中点「添加设备」。核对两端显示的配对码，完成后刷新手机列表。"},
  {title:"让手机播放到电脑",icon:Smartphone,
   text:"选中手机，点「连接音频」。iPhone 在控制中心切换播放目的地，安卓手机在媒体输出里选这台电脑。"},
  {title:"检查耳机与输出",icon:Headphones,action:"sound",label:"声音设置",
   text:"把要听的耳机设为 Windows 默认输出。已经接收声音却听不见时，检查混音器是否静音。"},
  {title:"识别手机音量通道",icon:AudioLines,action:"channel",label:"选择通道",
   text:"先在手机上播放几秒。自动识别失败时，优先选含手机名称和 A2DP Sink 的通道。无法确认时请用手机音量键。"}
];
const normal=value=>String(value).normalize("NFKC").replace(/\s+/g,"").toLowerCase();

function Guide({state,send}){
  const [initial]=useState(()=>state.canAdjust?2:state.live?3:state.devices.length?1:0);
  const [viewport,embla]=useEmblaCarousel({loop:false,startIndex:initial,align:"start",
    breakpoints:{"(prefers-reduced-motion: reduce)":{duration:0}}});
  const [active,select]=useState(initial);
  useEffect(()=>{
    if(!embla)return;
    function update(){select(embla.selectedScrollSnap())}
    update();embla.on("select",update).on("reInit",update);
    return ()=>{embla.off("select",update).off("reInit",update)};
  },[embla]);
  const move=direction=>direction>0?embla?.scrollNext():embla?.scrollPrev();
  return <section className="guide" aria-label="连接指引" aria-roledescription="轮播图" onKeyDown={e=>{
    if(e.key==="ArrowLeft"||e.key==="ArrowRight"){e.preventDefault();move(e.key==="ArrowLeft"?-1:1)}
  }}>
    <div className="subhead"><CircleHelp size={16}/><h2>连接指引</h2>
      <span className="index">0{active+1} / 04</span>
      <Tool hint="上一步" className="icon" disabled={!active} onClick={()=>move(-1)}><ChevronLeft size={17}/></Tool>
      <Tool hint="下一步" className="icon" disabled={active===steps.length-1} onClick={()=>move(1)}><ChevronRight size={17}/></Tool>
    </div>
    <div className="viewport" ref={viewport}>
      <div className="slides">{steps.map(({title,text,label,action,icon:Icon},i)=>
        <div className="slide" key={title} aria-hidden={active!==i} inert={active!==i}>
          <div className="diagram"><Icon size={26}/></div>
          <h3>{title}</h3>
          <p>{text}</p>
          {action&&<button className="link" disabled={action==="channel"&&(!state.ready||state.choosing)}
            onClick={()=>send(action)}>{label}<ArrowUpRight size={14}/></button>}
        </div>)}</div>
    </div>
    <div className="dots">{steps.map((step,index)=><button key={step.title}
      aria-label={"查看第 "+(index+1)+" 步"} aria-current={index===active?"step":undefined} onClick={()=>embla?.scrollTo(index)}/>)}</div>
  </section>;
}


function Title({send}){
  return <header onPointerDown={e=>{
    if(e.button===0&&!e.target.closest('button'))send("drag")
  }}>
    <div className="app-logo"><AudioLines size={22} strokeWidth={2.6}/></div>
    <strong>PhoneMix</strong><span>手机音频</span>
    <button className="compact" onClick={()=>send("classic")}><PanelsTopLeft size={16}/>精简模式</button>
    <i/>
    <Tool className="icon" hint="收起到托盘" onClick={()=>send("minimize")}><Minus size={18}/></Tool>
    <Tool className="icon close" hint="退出 PhoneMix" onClick={()=>send("close")}><X size={18}/></Tool>
  </header>
}

function DeviceResults({state,query,setQuery,select,expanded=false}){
  const disabled=state.busy||state.scanning||state.choosing;
  const term=normal(query);
  const available=useMemo(()=>term?state.devices.filter(d=>normal(d.label).includes(term)):state.devices,[state.devices,term]);
  const list=useRef(null);
  const active=state.live?"已连接":state.busy?"连接中":"已选";
  useEffect(()=>{
    // Keep a selected device in view without scrolling a small window to the sidebar.
    const el=list.current, row=el?.querySelector('[data-current="true"]');
    if(!el||term)return;
    if(!row){el.scrollTop=0;return}
    const bounds=el.getBoundingClientRect(), box=row.getBoundingClientRect();
    if(box.top<bounds.top)el.scrollTop+=box.top-bounds.top;
    if(box.bottom>bounds.bottom)el.scrollTop+=box.bottom-bounds.bottom;
  },[term,state.selected,state.busy,state.scanning,expanded]);
  const EmptyIcon=state.scanning?LoaderCircle:term?SearchX:Bluetooth;
  return <Command label="搜索手机" shouldFilter={false} loop defaultValue={state.selected>=0?String(state.selected):undefined}>
      <div className="search"><Search size={15}/><Command.Input placeholder="搜索设备" value={query}
        onValueChange={setQuery} spellCheck={false} disabled={disabled} autoComplete="off"/>
        {!!query?<button className="icon" aria-label="清除筛选" onClick={()=>setQuery("")}><X size={14}/></button>:!disabled&&<kbd>Ctrl K</kbd>}
      </div>
      <Command.List ref={list}>
        {!available.length&&<div className="empty" role="status"><div className="empty-icon"><EmptyIcon className={state.scanning?"spin":""} size={21}/></div>
          <strong>{state.scanning?"正在查找手机":term?"没有匹配的设备":"暂未发现手机"}</strong>
          <small>{state.scanning?"请保持蓝牙开启":term?"换个关键词或清除筛选":state.busy?"正在等待设备列表更新":"配对后刷新列表"}</small></div>}
        {available.map(device=>{
          const current=device.index===state.selected;
          return <Command.Item value={String(device.index)} key={device.index+"-"+device.label}
            aria-label={device.label+(current?"，"+active:"")} data-current={current} disabled={disabled}
            onSelect={()=>select(device.index)}>
            <i className="phone-icon"><Smartphone size={16}/></i>
            <span title={device.label}>{device.label}</span>
            {current&&<b className="current-label">{state.live?<AudioLines size={15}/>:state.busy?<LoaderCircle size={15} className="spin"/>:<Check size={15}/>}
              <small>{active}</small></b>}
          </Command.Item>
        })}
      </Command.List>
    </Command>;
}

function DeviceDialog({state,send,close,initial}){
  const dialog=useRef(null);
  const [query,setQuery]=useState(initial);
  useEffect(()=>{
    const el=dialog.current;
    el.showModal();
    if(!el.querySelector("[cmdk-input]").disabled)focusSearch();
    return ()=>el.close();
  },[]);
  useEffect(()=>{if(state.busy||state.scanning)setQuery("")},[state.busy,state.scanning]);
  return <dialog className="device-dialog" ref={dialog} aria-labelledby="device-title"
    onCancel={e=>{e.preventDefault();close()}} onClick={e=>{if(e.target===dialog.current)close()}}>
    <div className="device-sheet">
      <div className="subhead"><i className="dialog-icon"><Bluetooth size={20}/></i>
        <h2 id="device-title">{state.busy?"已配对的手机":"选择手机"}</h2>
        <span className="badge">{state.devices.length}</span>
        <button aria-label="关闭设备列表" className="icon" onClick={close}><X size={18}/></button>
      </div>
      <DeviceResults state={state} query={query} setQuery={setQuery} expanded
        select={index=>{send("select",index);close(true)}}/>
      <footer>
        <span>{state.busy?"断开音频后可切换手机":state.scanning?"正在查找已配对的手机…":"↑ ↓  切换　Enter  选择"}</span>
        <button className="link" onClick={()=>{close();send("pair")}}><Plus size={15}/>配对新设备</button>
      </footer>
    </div>
  </dialog>
}

function DeviceList({state,send,query,setQuery}){
  const [open,setOpen]=useState(false);
  const disabled=state.busy||state.scanning||state.choosing;
  return <section className="phones">
    <div className="subhead"><h2>已配对的手机</h2><span className="badge"><Count value={state.devices.length}/></span>
      <Tool hint={state.busy?"请先断开音频再刷新":"刷新已配对的手机"} className="icon refresh" disabled={disabled}
         onClick={()=>send("refresh")}><RefreshCw className={state.scanning?"spin":""} size={16}/></Tool>
      <Tool hint="展开设备列表" aria-haspopup="dialog" aria-expanded={open} className="icon expand" onClick={()=>setOpen(true)}><Expand size={16}/></Tool>
    </div>
    <DeviceResults state={state} query={query} setQuery={setQuery} select={index=>send("select",index)}/>
    <button onClick={()=>send("pair")} className="pair"><Plus size={16}/>配对新设备</button>
    {open&&<DeviceDialog state={state} send={send} initial={query}
      close={selected=>{if(selected===true)setQuery("");setOpen(false)}}/>}
  </section>
}

function Options({state,send}){
  const items=[
    ["auto","自动连接",RotateCcw,"启动时连接上次的手机"],
    ["shortcut","快捷静音",Keyboard,!state.shortcutEnabled||!state.live?"Ctrl + Shift + F9":state.shortcut],
    ["battery","手机电量",Battery,state.batteryEnabled?state.battery:"连接后每 10 分钟刷新"]
  ];
  return <section className="options">
    {items.map(([key,label,Icon,desc])=>
      <button className="opt" key={key} role="switch" aria-label={label}
          aria-checked={!!state[key+"Enabled"]} disabled={state.choosing}
          onClick={()=>send(key,-1,state[key+"Enabled"]?0:1)}>
        <Icon size={18}/><div><strong>{label}</strong><small title={desc}>{desc}</small></div><i/>
      </button>)}
  </section>
}

// Decorative route illustration. No simulated signal levels are shown to the user.
function Headset({active}){
  return <svg className="headset" viewBox="0 0 260 180" fill="none" aria-hidden>
    <defs>
      <linearGradient id="band" x2=".1" y2="1">
        <stop stopColor="#e6fff9"/><stop offset=".42" stopColor="#64e3cc"/><stop offset="1" stopColor="#1d7067"/>
      </linearGradient>
      <linearGradient id="cup" x2="1" y2=".25">
        <stop stopColor="#163b3a"/><stop offset=".34" stopColor="#58b9a8"/><stop offset="1" stopColor="#143839"/>
      </linearGradient>
      <radialGradient id="glow">
        <stop stopColor="#48ffc3" stopOpacity=".23"/><stop offset="1" stopColor="#48ffc3" stopOpacity="0"/>
      </radialGradient>
    </defs>
    <ellipse cx="130" cy="90" rx="122" ry="92" fill="url(#glow)"/>
    {[64,81,100,120].map((r,i)=><circle key={r} cx="130" cy="91" r={r} stroke="#82fce1" strokeOpacity={.2-.04*i}
      strokeWidth={i===1?2:1} strokeDasharray={i===1?"1 6":"none"}/>)}
    <path d="M88 107V85a42 42 0 0 1 84 0v22" stroke="#0c3230" strokeWidth="12"/>
    <path d="M88 107V85a42 42 0 0 1 84 0v22" stroke="url(#band)" strokeWidth="7"/>
    <path d="M89 76a42 42 0 0 1 82 0" stroke="#ebfff8" strokeWidth="1.7" transform="translate(0 -3)"/>
    {[1,-1].map(n=><g key={n} transform={"translate(130 110) scale("+n+",1) rotate(-12 -37 0)"}>
      <rect x="-53" y="-17" width="20" height="35" rx="10" fill="url(#cup)" stroke="#88e1cf"/>
      <rect x="-43" y="-23" width="17" height="47" rx="8.5" fill="#12342f" stroke="url(#band)" strokeWidth="2"/>
      <rect x="-41" y="-20" width="9" height="41" rx="4.5" fill="url(#cup)" opacity=".75"/>
    </g>)}
    {[4,14,24,11,34,18,8,15,5].map((height,i)=><rect key={i} x={109+i*5} y={100-height/2} rx="1.5"
        width="3" height={height} fill={active?"#78ffdb":"#66b1a5"}/>)}
  </svg>
}

function Overview({state,send,query}){
  const canAct=!state.choosing&&(state.busy||(!state.scanning&&state.selected>=0&&
    (!query||state.devices.some(d=>d.index===state.selected&&normal(d.label).includes(normal(query))))));
  const action=state.live?"disconnect":state.busy?"cancel":"connect";
  const name=state.live?"断开音频":state.busy?"取消连接":"连接音频";
  const pending=state.busy&&!state.live||state.scanning&&!state.busy;
  const receiving=state.status==="正在接收音频";
  const Icon=state.busy?Power:Bluetooth;
  const filtered=normal(query)&&!canAct&&!state.busy&&!state.scanning;
  return <section className={"overview"+(state.live?" live":"")+(receiving?" receiving":"")}>
    <Headset active={receiving}/>
    <div className="intro">
      <div className="state" aria-live="polite">{pending?<LoaderCircle size={14} className="spin"/>:<i/>}{state.status}</div>
      <h1 title={state.current}>{filtered?"请选择手机":state.current||(state.scanning?"正在查找手机":"连接手机音频")}</h1>
      <p title={state.hint}>{filtered?"请在筛选结果中选择要连接的手机。":state.hint}</p>
      <div className="controls">
        <button className={state.busy?"disconnect":"primary"} disabled={!canAct} onClick={()=>send(action,state.selected)}>
          <Icon size={16}/>{name}
        </button>
        {state.live&&<button className="reconnect" disabled={!state.ready||state.scanning||state.choosing}
          onClick={()=>send("reconnect",state.selected)}><RefreshCw size={14}/>重连</button>}
      </div>
    </div>
  </section>
}

function Levels({state,send}){
  const [drag,setDrag]=useState(null);
  const value=drag??state.volume??0;
  const active=state.canAdjust&&!state.choosing&&state.ready;
  function change(level){
    if(!active)return;
    const n=Math.max(0,Math.min(100,level));
    setDrag(n);
    send("level",-1,n);
  }
  useEffect(()=>{setDrag(null)},[state.rev]);
  useEffect(()=>{
    if(drag===null)return;
    const timeout=setTimeout(()=>setDrag(null),320);
    return ()=>clearTimeout(timeout)
  },[drag]);
  const Volume=state.muted?VolumeX:Volume2;
  return <section className="levels">
    <div className="subhead"><h2>手机音量</h2>
      <strong className="volume">{active?<><Count value={value}/> <small>%</small></>:"—"}</strong>
      <button className="mute" aria-pressed={state.muted} disabled={!active} onClick={()=>send("mute")}>
        <Volume size={17}/>{state.muted?"恢复声音":"静音"}
      </button>
    </div>
    <input type="range" min="0" max="100" step="1" aria-label="手机音量" aria-valuetext={value+"%"} disabled={!active}
      style={{"--level":value+"%"}} value={value} onChange={e=>change(+e.target.value)} onKeyDown={e=>{
        if(e.ctrlKey||e.altKey){e.preventDefault();return}
        const step=e.shiftKey?5:1;
        const n={ArrowLeft:-step,ArrowDown:-step,ArrowUp:step,ArrowRight:step,PageUp:5,PageDown:-5}[e.key];
        if(n){e.preventDefault();change(value+n)}
      }}/>
    <div className="row"><Headphones size={16}/><span title={state.output}>{state.output}</span>
      <button className="link" onClick={()=>send("sound")}>声音设置<ArrowUpRight size={14}/></button>
      <button className="link mixer" onClick={()=>send("mixer")}>混音器<ArrowUpRight size={14}/></button></div>
    <div className="row"><SlidersHorizontal size={16}/><span title={state.channel}>{state.channel}</span>
      <button className="link channel" disabled={!state.ready||state.choosing} onClick={()=>send("channel")}>选择通道<ChevronRight size={14}/></button></div>
  </section>
}

function focusSearch(){
  const input=document.querySelector("dialog[open] [cmdk-input]")||document.querySelector("[cmdk-input]");
  if(input?.disabled){toast.info("请在设备空闲时搜索");return}
  input?.focus();input?.select();
}
function Assistant({state}){
  const [query,setQuery]=useState("");
  const send=(type,index=-1,value)=>bridge.postMessage({type,rev:state.rev,index,value});
  useEffect(()=>{if(state.busy||state.scanning)setQuery("")},[state.busy,state.scanning]);
  useEffect(()=>{
    function key(e){
      if(e.isComposing||e.defaultPrevented)return;
      if(e.key==="Escape"&&!document.querySelector("dialog[open]")){setQuery("");e.target.blur?.()}
      if((e.ctrlKey&&e.key.toLowerCase()==="k")||e.key==="F1"){
        e.preventDefault();focusSearch()
      }
    }
    window.addEventListener("keydown",key);return ()=>window.removeEventListener("keydown",key);
  },[]);
  return <div className="desk-app">
    <Title send={send}/>
    <div className="body">
      <aside>
        <DeviceList state={state} send={send} query={query} setQuery={setQuery}/>
        <Options state={state} send={send}/>
      </aside>
      <main>
        <Overview state={state} send={send} query={query}/>
        <Levels state={state} send={send}/>
        <Guide state={state} send={send}/>
      </main>
    </div>
    <Notices/>
  </div>;
}
let previous;
bridge?.addEventListener("message",({data})=>{
  if(data.type==="search"){focusSearch();return}
  if(data.type==="notice"){(data.error?toast.error:toast.success)(data.message);return}
  if(data.type!=="state")return;
  if(previous&&previous.live!==data.live)(data.live?toast.success:toast.info)(data.live?"音频连接已打开":"音频连接已断开");
  if(previous&&previous.muted!==data.muted&&data.canAdjust)toast.info(data.muted?"手机已静音":"手机声音已恢复");
  previous=data;
  root.render(<Assistant state={data}/>);
});
if(bridge)bridge.postMessage({type:"ready"});
else root.render(<p>请从 PhoneMix.exe 打开手机音频控制台。</p>);
