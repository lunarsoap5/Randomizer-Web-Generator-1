// Preserve message and stack separately (Firefox stacks omit the message).
export function describeError(e, depth=0){
 if(depth>4)return '[nested error limit]';
 if(e==null||typeof e!=='object')return String(e);
 const message=`${e.name||'Error'}: ${e.message||String(e)}`;
 const stack=typeof e.stack==='string'?e.stack:'';
 const nested=Array.isArray(e.errors)?e.errors.map(x=>describeError(x,depth+1)):[];
 if(e.cause)nested.push(describeError(e.cause,depth+1));
 return [message,stack&&!stack.includes(message)?stack:'',...nested.map(x=>'Caused by: '+x)].filter(Boolean).join('\n');
}
