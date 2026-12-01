window.notas = {
    /**
     * Activa arrastrar y ordenar en un contenedor. Por defecto: tarjetas (.cd) con agarre (.grip)
     * y avisa a .NET con el método "Mover"; `opciones` permite cambiar los tres.
     * Con `revertir: false` no devuelve el nodo a su lugar: .NET debe volver a crear la lista
     * (cambiando su @key), porque Blazor no reubica bien componentes NavLink movidos a mano.
     */
    sortable(el, dotnet, opciones = {}) {
        const { handle = '.grip', draggable = '.cd', metodo = 'Mover', revertir = true } = opciones;
        const s = Sortable.create(el, {
            handle: handle || undefined,   // null = se arrastra desde cualquier parte del elemento
            draggable,
            animation: 180,
            easing: 'cubic-bezier(0.32, 0.72, 0, 1)',
            ghostClass: 'arrastrando',
            // El WebView2 de WPF (modo composición) no entrega el arrastre nativo de HTML5
            // con el mouse real: se arrastra con eventos de puntero.
            forceFallback: true,
            fallbackClass: 'arrastre-flotante',
            fallbackOnBody: true,   // la copia flotante va a <body>, no dentro de la lista que Blazor administra
            fallbackTolerance: 3,
            onEnd(e) {
                if (e.oldIndex === e.newIndex) return;
                if (revertir) {
                    // Devuelve el nodo a su lugar: Blazor es quien reordena el DOM.
                    e.item.remove();
                    e.from.insertBefore(e.item, e.from.children[e.oldIndex] ?? null);
                }
                dotnet.invokeMethodAsync(metodo, e.oldDraggableIndex, e.newDraggableIndex);
            }
        });
        return { destroy: () => s.destroy() };
    },

    /**
     * Columna de selector tipo rueda (estilo iOS). Avisa a .NET con el índice elegido.
     * Se mueve con la rueda del mouse (un paso por muesca), arrastrando, con clic y con flechas.
     */
    rueda(el, dotnet, metodo, indice) {
        const H = 28;
        const items = [...el.querySelectorAll('.rueda-item')];
        const n = items.length;
        let actual = indice, timer = 0, arrastre = null;

        const pintar = () => {
            const c = el.scrollTop / H;
            items.forEach((it, i) => {
                const d = Math.min(Math.abs(i - c), 3);
                it.style.opacity = (1 - d * 0.3).toFixed(2);
                it.style.transform = `perspective(240px) rotateX(${((c - i) * 20).toFixed(1)}deg) scale(${(1 - d * 0.05).toFixed(3)})`;
                it.classList.toggle('sel', i === Math.round(c));
            });
        };

        const ir = (i, suave = true) => {
            i = Math.max(0, Math.min(n - 1, i));
            el.scrollTo({ top: i * H, behavior: suave ? 'smooth' : 'instant' });
            if (i !== actual) {
                actual = i;
                dotnet.invokeMethodAsync(metodo, i);
            }
        };

        const alDesplazar = () => {
            requestAnimationFrame(pintar);
            clearTimeout(timer);
            if (!arrastre) timer = setTimeout(() => ir(Math.round(el.scrollTop / H)), 110);
        };

        const alRueda = e => {
            e.preventDefault();
            ir(actual + Math.sign(e.deltaY));
        };

        const alPresionar = e => {
            arrastre = { y: e.clientY, top: el.scrollTop, t: performance.now(), v: 0, movido: false };
            el.setPointerCapture(e.pointerId);
        };

        const alMover = e => {
            if (!arrastre) return;
            const dy = e.clientY - arrastre.y;
            if (Math.abs(dy) > 3) arrastre.movido = true;
            const ahora = performance.now();
            const nuevo = arrastre.top - dy;
            arrastre.v = (nuevo - el.scrollTop) / Math.max(1, ahora - arrastre.t);
            arrastre.t = ahora;
            el.scrollTop = nuevo;
        };

        const alSoltar = e => {
            if (!arrastre) return;
            const { movido, v } = arrastre;
            arrastre = null;
            if (!movido) {
                // Clic: con el puntero capturado el target es la columna, así que se calcula
                // la fila por posición (hay 2 filas de relleno arriba).
                const y = e.clientY - el.getBoundingClientRect().top + el.scrollTop;
                ir(Math.floor(y / H) - 2);
                return;
            }
            // Inercia simple: proyecta la velocidad del arrastre.
            ir(Math.round((el.scrollTop + v * 120) / H));
        };

        const alTecla = e => {
            if (e.key === 'ArrowUp') { e.preventDefault(); ir(actual - 1); }
            else if (e.key === 'ArrowDown') { e.preventDefault(); ir(actual + 1); }
        };

        el.scrollTop = actual * H;
        pintar();
        el.addEventListener('scroll', alDesplazar);
        el.addEventListener('wheel', alRueda, { passive: false });
        el.addEventListener('pointerdown', alPresionar);
        el.addEventListener('pointermove', alMover);
        el.addEventListener('pointerup', alSoltar);
        el.addEventListener('pointercancel', alSoltar);
        el.addEventListener('keydown', alTecla);

        return {
            fijar: i => ir(i, false),
            destroy() {
                clearTimeout(timer);
                el.removeEventListener('scroll', alDesplazar);
                el.removeEventListener('wheel', alRueda);
                el.removeEventListener('pointerdown', alPresionar);
                el.removeEventListener('pointermove', alMover);
                el.removeEventListener('pointerup', alSoltar);
                el.removeEventListener('pointercancel', alSoltar);
                el.removeEventListener('keydown', alTecla);
            }
        };
    },

    /** Pone el tema de la página ("claro" u oscuro) y el de los editores Monaco abiertos. */
    aplicarTema(claro) {
        document.documentElement.dataset.tema = claro ? 'claro' : 'oscuro';
        if (window.monaco?.editor && window.notas.temaDefinido) monaco.editor.setTheme(window.notas.temaMonaco());
    },

    temaMonaco() {
        return document.documentElement.dataset.tema === 'claro' ? 'notas-claro' : 'notas-oscuro';
    },

    definirTemasMonaco() {
        if (window.notas.temaDefinido) return;
        monaco.editor.defineTheme('notas-oscuro', {
            base: 'vs-dark',
            inherit: true,
            rules: [
                { token: 'keyword', foreground: '569cd6' },
                { token: 'string', foreground: 'ce9178' },
                { token: 'string.sql', foreground: 'ce9178' }, // vs-dark la pinta de rojo puro
                { token: 'number', foreground: 'b5cea8' },
                { token: 'comment', foreground: '6a9955' },
            ],
            colors: {
                'editor.background': '#1e1e1e',
                'editorLineNumber.foreground': '#5a5a5a',
                'editorLineNumber.activeForeground': '#c6c6c6',
            },
        });
        monaco.editor.defineTheme('notas-claro', {
            base: 'vs',
            inherit: true,
            rules: [],
            colors: {
                'editor.background': '#ffffff',
                'editorLineNumber.foreground': '#aaaaaa',
                'editorLineNumber.activeForeground': '#444444',
            },
        });
        window.notas.temaDefinido = true;
    },

    /**
     * Prepara un editor Monaco: tema con los colores del mockup y atajos Ctrl+S / Ctrl+Shift+C.
     * Se usa addAction (atado a este editor) y no addCommand, que en Monaco es global y
     * seguiría llamando a un editor ya destruido cuando se vuelve a crear.
     */
    prepararEditor(editorId, dotnet) {
        window.notas.definirTemasMonaco();
        monaco.editor.setTheme(window.notas.temaMonaco());

        const editor = window.blazorMonaco.editor.getEditor(editorId);
        const { KeyMod, KeyCode } = monaco;
        editor.addAction({
            id: 'notas.guardar', label: 'Guardar archivo',
            keybindings: [KeyMod.CtrlCmd | KeyCode.KeyS],
            run: () => dotnet.invokeMethodAsync('AtajoGuardar'),
        });
        editor.addAction({
            id: 'notas.copiar', label: 'Copiar todo el archivo',
            keybindings: [KeyMod.CtrlCmd | KeyMod.Shift | KeyCode.KeyC],
            run: () => dotnet.invokeMethodAsync('AtajoCopiar'),
        });
        editor.addAction({
            id: 'notas.exportar', label: 'Exportar archivo',
            keybindings: [KeyMod.CtrlCmd | KeyCode.KeyE],
            run: () => dotnet.invokeMethodAsync('AtajoExportar'),
        });
    },

    /**
     * Atajos de toda la app. `atajos` es { "ctrl+k": ["nombre", "cuando"], ... } y cada uno llama a
     * .NET con Atajo(nombre). "cuando" decide según dónde esté el foco:
     *  - "siempre": también escribiendo (Ctrl+K, Ctrl+N, Ctrl+1…).
     *  - "noEditor": en todos lados salvo dentro de Monaco, que tiene el suyo (Ctrl+S, Ctrl+/, Ctrl+D…).
     *  - "noCampos": solo si no se está escribiendo en un campo ni en el editor (flechas, Supr, Enter…).
     * Se escucha en fase de captura para ganarle a Monaco (que usa Ctrl+K para combinaciones).
     */
    atajosGlobales(dotnet, atajos) {
        document.addEventListener('keydown', e => {
            const activo = document.activeElement;
            if (activo?.dataset?.capturaAtajo !== undefined) return; // capturando un atajo en Configuración
            const tecla = e.key.toLowerCase();
            // En teclados en español "/" se escribe con Mayús+7: para símbolos no se cuenta Mayús.
            const esSimbolo = e.key.length === 1 && !/[\p{L}\p{N}]/u.test(e.key);
            const combo = [e.ctrlKey && 'ctrl', e.shiftKey && !esSimbolo && 'shift', e.altKey && 'alt', tecla]
                .filter(Boolean).join('+');
            const atajo = atajos[combo];
            if (!atajo) return;
            const [nombre, cuando] = atajo;
            const enEditor = !!activo?.closest?.('.monaco-editor');
            const enCampo = enEditor || activo?.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(activo?.tagName);
            if ((cuando === 'noEditor' && enEditor) || (cuando === 'noCampos' && enCampo)) return;
            if (e.repeat && !nombre.startsWith('arriba') && !nombre.startsWith('abajo')) { e.preventDefault(); return; }
            e.preventDefault();
            e.stopPropagation();
            dotnet.invokeMethodAsync('Atajo', nombre);
        }, true);
    },

    /** Desplaza lo mínimo para que un elemento de una lista con scroll quede visible. */
    verEnLista(id) {
        document.getElementById(id)?.scrollIntoView({ block: 'nearest' });
    },

    /** Selecciona en el editor la primera aparición de lo buscado (sin distinguir mayúsculas). */
    buscarEnEditor(editorId, texto) {
        const editor = window.blazorMonaco.editor.getEditor(editorId, true);
        const palabras = texto.match(/[\p{L}\p{N}_]+/gu);
        if (!editor || !palabras) return;
        const modelo = editor.getModel();
        // Primero la frase completa; si no aparece, la primera palabra.
        const coincidencias = modelo.findMatches(texto.trim(), false, false, false, null, false);
        const encontrada = coincidencias[0] ?? modelo.findMatches(palabras[0], false, false, false, null, false)[0];
        if (!encontrada) return;
        // La búsqueda es por prefijo ("presup"): se selecciona la palabra completa ("presupuesto").
        let rango = encontrada.range;
        const palabra = modelo.getWordAtPosition(rango.getStartPosition());
        if (palabra && rango.startLineNumber === rango.endLineNumber && palabra.endColumn > rango.endColumn)
            rango = new monaco.Range(rango.startLineNumber, rango.startColumn, rango.endLineNumber, palabra.endColumn);
        editor.setSelection(rango);
        editor.revealRangeInCenter(rango);
        editor.focus();
    },

    /** Desplaza la vista hasta un elemento (p. ej. una reunión abierta desde un aviso). */
    verElemento(id) {
        requestAnimationFrame(() => document.getElementById(id)?.scrollIntoView({ behavior: 'smooth', block: 'center' }));
    },

    /**
     * Ayudas de markdown para un textarea: formato (barra y Ctrl+B / Ctrl+I), Enter que continúa
     * listas y citas, y Tab / Mayús+Tab para sangrar ítems de lista.
     * Los cambios se escriben con execCommand('insertText'): conserva Ctrl+Z y dispara "input",
     * así que el @bind de Blazor se entera solo.
     */
    campoMarkdown(area) {
        const LISTA = /^(\s*)(?:([-*+>])|(\d+)([.)]))(\s+)/;

        const reemplazar = (inicio, fin, texto, selInicio = inicio + texto.length, selFin = selInicio) => {
            area.focus();
            area.setSelectionRange(inicio, fin);
            if (texto) document.execCommand('insertText', false, texto);
            else if (inicio !== fin) document.execCommand('delete');
            area.setSelectionRange(selInicio, selFin);
        };

        // Rango de las líneas completas que toca la selección.
        const lineas = () => {
            const v = area.value, s = area.selectionStart;
            let e = area.selectionEnd;
            if (e > s && v[e - 1] === '\n') e--;
            const inicio = v.lastIndexOf('\n', s - 1) + 1;
            const corte = v.indexOf('\n', e);
            return { inicio, fin: corte === -1 ? v.length : corte };
        };

        const envolver = marca => {
            const v = area.value, s = area.selectionStart, e = area.selectionEnd;
            const sel = v.slice(s, e);
            const n = marca.length;
            if (marca === '`' && sel.includes('\n')) {
                const bloque = '```\n' + sel.replace(/\n$/, '') + '\n```';
                return reemplazar(s, e, bloque, s + 4, s + 4 + sel.replace(/\n$/, '').length);
            }
            if (sel.length >= 2 * n && sel.startsWith(marca) && sel.endsWith(marca))
                return reemplazar(s, e, sel.slice(n, -n), s, e - 2 * n);
            if (v.slice(s - n, s) === marca && v.slice(e, e + n) === marca)
                return reemplazar(s - n, e + n, sel, s - n, e - n);
            reemplazar(s, e, marca + sel + marca, s + n, e + n);
        };

        // Antepone (o quita, si todas lo tienen) un prefijo a cada línea seleccionada.
        const prefijar = tipo => {
            const { inicio, fin } = lineas();
            const colapsada = area.selectionStart === area.selectionEnd;
            const filas = area.value.slice(inicio, fin).split('\n');
            const con = filas.filter(f => f.trim());
            const quitarLista = f => f.replace(LISTA, '$1');
            let nuevas;
            if (tipo === 'titulo') {
                const tiene = f => /^#{1,6}\s/.test(f);
                const todas = con.length && con.every(tiene);
                nuevas = filas.map(f => !f.trim() ? f : todas ? f.replace(/^#{1,6}\s+/, '') : '## ' + f.replace(/^#{1,6}\s+/, ''));
            } else {
                const patrones = { vinetas: /^\s*[-*+]\s/, numerada: /^\s*\d+[.)]\s/, cita: /^\s*>\s/ };
                const todas = con.length && con.every(f => patrones[tipo].test(f));
                let num = 0;
                nuevas = filas.map(f => {
                    if (!f.trim()) return f;
                    const sangria = f.match(/^\s*/)[0];
                    const texto = quitarLista(f).slice(sangria.length);
                    if (todas) return sangria + texto;
                    const marca = tipo === 'vinetas' ? '- ' : tipo === 'cita' ? '> ' : `${++num}. `;
                    return sangria + marca + texto;
                });
            }
            const texto = nuevas.join('\n');
            if (colapsada) reemplazar(inicio, fin, texto);
            else reemplazar(inicio, fin, texto, inicio, inicio + texto.length);
        };

        const formato = tipo => {
            switch (tipo) {
                case 'negrita': return envolver('**');
                case 'italica': return envolver('_');
                case 'codigo': return envolver('`');
                default: return prefijar(tipo);
            }
        };

        // Enter dentro de una lista o cita: sigue con la viñeta / el número siguiente.
        // En un ítem vacío, sale de la lista.
        const enter = e => {
            const v = area.value, s = area.selectionStart;
            const inicio = v.lastIndexOf('\n', s - 1) + 1;
            const corte = v.indexOf('\n', s);
            const fin = corte === -1 ? v.length : corte;
            const linea = v.slice(inicio, fin);
            const m = linea.match(LISTA);
            if (!m || s < inicio + m[0].length) return;
            e.preventDefault();
            if (!linea.slice(m[0].length).trim() && area.selectionEnd === s)
                return reemplazar(inicio, fin, '');
            const [, sangria, simbolo, numero, sep] = m;
            const marca = simbolo ? simbolo + ' ' : `${Number(numero) + 1}${sep} `;
            reemplazar(s, area.selectionEnd, '\n' + sangria + marca);
        };

        // Tab / Mayús+Tab sobre ítems de lista. Se sangra hasta donde empieza el texto del ítem
        // de arriba (lo que pide markdown para anidar) y se des-sangra hasta el ítem padre.
        const tab = e => {
            const { inicio, fin } = lineas();
            const v = area.value;
            const filas = v.slice(inicio, fin).split('\n');
            if (!filas.every(f => !f.trim() || /^\s*([-*+]|\d+[.)])\s/.test(f))) return;
            e.preventDefault();
            const anteriores = v.slice(0, inicio).split('\n').reverse();
            const colapsada = area.selectionStart === area.selectionEnd;
            const desde = area.selectionStart - inicio;
            let previas = anteriores;
            const nuevas = filas.map(f => {
                if (!f.trim()) return f;
                const sangria = f.match(/^\s*/)[0].length;
                const items = previas.map(p => p.match(/^(\s*)([-*+]|\d+[.)])(\s+)/)).filter(Boolean);
                let resultado;
                if (e.shiftKey) {
                    if (!sangria) resultado = f;
                    else {
                        const padre = items.find(m => m[1].length < sangria);
                        resultado = ' '.repeat(padre ? padre[1].length : 0) + f.trimStart();
                    }
                } else {
                    const hermano = items.find(m => m[1].length <= sangria);
                    const extra = hermano && hermano[1].length === sangria ? hermano[0].length - sangria : 2;
                    resultado = ' '.repeat(sangria + extra) + f.trimStart().replace(/^\d+([.)])/, '1$1');
                }
                previas = [resultado, ...previas];
                return resultado;
            });
            const texto = nuevas.join('\n');
            if (colapsada && filas.length === 1) {
                const delta = texto.length - filas[0].length;
                const pos = Math.max(inicio, inicio + desde + delta);
                reemplazar(inicio, fin, texto, pos, pos);
            } else reemplazar(inicio, fin, texto, inicio, inicio + texto.length);
        };

        const alTecla = e => {
            if (e.isComposing) return;
            if (e.ctrlKey && !e.shiftKey && !e.altKey && (e.key === 'b' || e.key === 'i')) {
                e.preventDefault();
                formato(e.key === 'b' ? 'negrita' : 'italica');
            } else if (e.key === 'Enter' && !e.ctrlKey && !e.shiftKey && !e.altKey) enter(e);
            else if (e.key === 'Tab' && !e.ctrlKey && !e.altKey) tab(e);
        };

        area.addEventListener('keydown', alTecla);
        return {
            formato,
            enfocar: () => area.focus(),
            destroy: () => area.removeEventListener('keydown', alTecla),
        };
    }
};
