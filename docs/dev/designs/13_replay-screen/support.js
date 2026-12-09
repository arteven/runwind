// Minimal stand-in for the design canvas runtime, so the *.dc.html boards open in a plain browser.
// Supports what these boards use: {{ dotted.path }} holes, <sc-for>, <sc-if>, <dc-import>, <helmet>,
// data-props defaults and a DCLogic class with renderVals(). No events or state.
// <dc-import> loads the sibling file with a synchronous request, so serve the folder over HTTP
// (python3 -m http.server) rather than opening it from file://.
(function () {
  class DCLogic {
    constructor(props) { this.props = props; this.state = {}; }
    setState() {}
    forceUpdate() {}
  }

  const HOLE = /\{\{\s*([^}]+?)\s*\}\}/g;
  const WHOLE = /^\{\{\s*([^}]+?)\s*\}\}$/;

  function lookup(path, scope) {
    if (path === 'true') return true;
    if (path === 'false') return false;
    if (path === 'null') return null;
    if (/^-?\d+(\.\d+)?$/.test(path)) return Number(path);
    if (/^'.*'$|^".*"$/.test(path)) return path.slice(1, -1);
    return path.split('.').reduce((v, k) => (v == null ? undefined : v[k]), scope);
  }

  const interp = (text, scope) => text.replace(HOLE, (_, p) => {
    const v = lookup(p, scope);
    return v == null ? '' : String(v);
  });

  const raw = (text, scope) => {
    const m = WHOLE.exec(text.trim());
    return m ? lookup(m[1], scope) : interp(text, scope);
  };

  const camel = (s) => s.replace(/-([a-z])/g, (_, c) => c.toUpperCase());

  function parseFile(source) {
    const doc = new DOMParser().parseFromString(source, 'text/html');
    const xdc = doc.querySelector('x-dc');
    const script = doc.querySelector('script[data-dc-script]');
    let defaults = {};
    try {
      const spec = JSON.parse(script.getAttribute('data-props') || '{}');
      for (const [k, v] of Object.entries(spec)) if (!k.startsWith('$') && v && 'default' in v) defaults[k] = v.default;
    } catch (e) { console.error('data-props', e); }
    const Component = new Function('DCLogic', script.textContent + '\nreturn Component;')(DCLogic);
    const helmet = xdc.querySelector('helmet');
    if (helmet) helmet.remove();
    return { xdc, helmet, defaults, Component };
  }

  const loadedHelmets = new Set();
  function mountHelmet(name, helmet) {
    if (!helmet || loadedHelmets.has(name)) return;
    loadedHelmets.add(name);
    for (const n of Array.from(helmet.childNodes)) document.head.appendChild(document.importNode(n, true));
  }

  const cache = {};
  function loadComponent(name) {
    if (!cache[name]) {
      const req = new XMLHttpRequest();
      req.open('GET', name + '.dc.html', false);
      req.send();
      cache[name] = parseFile(req.responseText);
    }
    return cache[name];
  }

  function renderComponent(file, name, props) {
    mountHelmet(name, file.helmet);
    const merged = { ...file.defaults, ...props };
    const scope = new file.Component(merged).renderVals() || {};
    const frag = document.createDocumentFragment();
    for (const n of Array.from(file.xdc.childNodes)) renderNode(n, scope).forEach((c) => frag.appendChild(c));
    return frag;
  }

  function renderChildren(node, scope) {
    const out = [];
    for (const c of Array.from(node.childNodes)) out.push(...renderNode(c, scope));
    return out;
  }

  function renderNode(node, scope) {
    if (node.nodeType === Node.TEXT_NODE) return [document.createTextNode(interp(node.textContent, scope))];
    if (node.nodeType !== Node.ELEMENT_NODE) return [];
    const tag = node.localName;
    if (tag === 'sc-for') {
      const list = raw(node.getAttribute('list') || '', scope) || [];
      const as = node.getAttribute('as') || 'item';
      const out = [];
      Array.from(list).forEach((item, i) => out.push(...renderChildren(node, { ...scope, [as]: item, $index: i })));
      return out;
    }
    if (tag === 'sc-if') return raw(node.getAttribute('value') || '', scope) ? renderChildren(node, scope) : [];
    if (tag === 'dc-import') {
      const name = node.getAttribute('name');
      const props = {};
      for (const a of Array.from(node.attributes)) {
        if (a.name === 'name' || a.name.startsWith('hint-')) continue;
        props[camel(a.name)] = raw(a.value, scope);
      }
      const host = document.createElement('div');
      host.appendChild(renderComponent(loadComponent(name), name, props));
      return [host];
    }
    const el = node.namespaceURI === 'http://www.w3.org/2000/svg'
      ? document.createElementNS(node.namespaceURI, node.tagName)
      : document.createElement(tag);
    for (const a of Array.from(node.attributes)) el.setAttribute(a.name, interp(a.value, scope));
    renderChildren(node, scope).forEach((c) => el.appendChild(c));
    return [el];
  }

  document.addEventListener('DOMContentLoaded', () => {
    const file = parseFile(document.documentElement.outerHTML);
    const frag = renderComponent(file, location.pathname, {});
    document.body.replaceChildren(frag);
  });
})();
