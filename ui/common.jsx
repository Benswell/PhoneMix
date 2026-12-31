import {useState} from "react";
import {autoUpdate, flip, offset, shift, useDismiss, useFloating, useFocus, useHover, useInteractions, useRole, FloatingPortal} from "@floating-ui/react";
import {Toaster} from "sonner";
import NumberFlow from "@number-flow/react";

export function Count({value, ...props}) {
  return <NumberFlow value={value} locales="zh-CN" respectMotionPreference {...props}/>;
}

export function Notices() {
  return <Toaster theme="dark" position="bottom-center" duration={3400} visibleToasts={2} closeButton
    toastOptions={{style:{fontFamily:'"Microsoft YaHei UI",sans-serif', background:"#202936",color:"#f0f7ff",border:"1px solid #415466",fontSize:13}}}/>;
}

export function Tool({hint,children,portal,...props}) {
  const [open, setOpen] = useState(false);
  const {refs, floatingStyles, context} = useFloating({
    open, onOpenChange:setOpen, placement:"top", strategy:"fixed",
    middleware:[offset(9), flip(), shift({padding:10})], whileElementsMounted:autoUpdate
  });
  const {getReferenceProps,getFloatingProps} = useInteractions([
    useHover(context,{delay:{open:370,close:10},move:false}),useFocus(context),useDismiss(context),useRole(context,{role:"tooltip"})
  ]);
  return <>
    <button type="button" aria-label={hint} ref={refs.setReference} {...getReferenceProps({...props, onClick:e=>{setOpen(false);props.onClick?.(e)}})}>
      {children}
    </button>
    {open && <FloatingPortal root={portal}><span className="desk-float" ref={refs.setFloating}
      style={floatingStyles} {...getFloatingProps()}>{hint}</span></FloatingPortal>}
  </>;
}
