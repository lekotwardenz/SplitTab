window.splitTabLedger = {
    copyText: async function (text) {
        if (!text) return false;
        try {
            if (navigator.clipboard && window.isSecureContext) {
                await navigator.clipboard.writeText(text);
                return true;
            }
        } catch (err) {
            // Fallback below
        }

        const textArea = document.createElement("textarea");
        textArea.value = text;
        textArea.style.position = "fixed";
        textArea.style.opacity = "0";
        document.body.appendChild(textArea);
        textArea.focus();
        textArea.select();
        try {
            return document.execCommand("copy");
        } catch (err) {
            return false;
        } finally {
            document.body.removeChild(textArea);
        }
    },

    _renderReceiptCanvas: function (data) {
        const dpr = 2;
        const width = 720;
        const padX = 40;
        const contentW = width - padX * 2;
        const lineH = 22;

        // Measure dynamic height
        let h = 44; // top padding
        h += 82;    // header block
        h += 20;    // divider
        h += 126;   // summary 2x2 grid
        h += 28;    // gap

        // One-Off Expenses
        h += 30;
        h += Math.max(1, (data.expenses || []).length) * 34 + 16;

        // Recurring Subscriptions
        h += 30;
        h += Math.max(1, (data.subscriptions || []).length) * 34 + 16;

        // Member Balances
        h += 30;
        h += 24; // column header
        h += Math.max(1, (data.balances || []).length) * 26 + 16;

        // Suggested Transfers
        h += 30;
        h += Math.max(1, (data.transfers || []).length) * 26 + 24;
        h += 36; // footer

        const canvas = document.createElement("canvas");
        canvas.width = width * dpr;
        canvas.height = h * dpr;
        const ctx = canvas.getContext("2d");
        ctx.scale(dpr, dpr);

        // Background
        ctx.fillStyle = "#FFFFFF";
        ctx.fillRect(0, 0, width, h);

        // Top accent bar
        ctx.fillStyle = "#6C5CE7";
        ctx.fillRect(0, 0, width, 6);

        let y = 42;

        // Eyebrow
        ctx.fillStyle = "#6C5CE7";
        ctx.font = "700 11px Inter, system-ui, sans-serif";
        ctx.fillText("SPLITTAB RECEIPT", padX, y);
        y += 28;

        // Title
        ctx.fillStyle = "#141414";
        ctx.font = "700 24px Inter, system-ui, sans-serif";
        ctx.fillText(data.title || "SplitTab Ledger", padX, y);
        y += 22;

        // Currency & Generated timestamp
        ctx.fillStyle = "#666666";
        ctx.font = "500 12px Inter, system-ui, sans-serif";
        ctx.fillText(`Currency: ${data.currency || ""}   •   Generated: ${data.generatedAt || ""}`, padX, y);
        y += 22;

        // Divider
        ctx.strokeStyle = "#E5E5E5";
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.moveTo(padX, y);
        ctx.lineTo(width - padX, y);
        ctx.stroke();
        y += 20;

        // Summary 2x2 Grid
        const boxW = (contentW - 14) / 2;
        const boxH = 52;
        const summaryCards = [
            { label: "Total Group Spend", value: data.totalGroupSpend, accent: "#B96D24" },
            { label: "One-Off Bills", value: data.totalOneOffBills, accent: "#141414" },
            { label: "Accrued Subscriptions", value: data.totalAccruedSubscriptions, accent: "#141414" },
            { label: "Settled Payments", value: data.totalSettledPayments, accent: "#047857" }
        ];

        summaryCards.forEach((card, idx) => {
            const col = idx % 2;
            const row = Math.floor(idx / 2);
            const bx = padX + col * (boxW + 14);
            const by = y + row * (boxH + 10);

            ctx.fillStyle = "#F7F7FA";
            ctx.strokeStyle = "#E8E8EE";
            ctx.lineWidth = 1;
            ctx.beginPath();
            ctx.roundRect(bx, by, boxW, boxH, 8);
            ctx.fill();
            ctx.stroke();

            ctx.fillStyle = "#666666";
            ctx.font = "600 11px Inter, system-ui, sans-serif";
            ctx.fillText(card.label, bx + 14, by + 20);

            ctx.fillStyle = card.accent;
            ctx.font = "700 15px Inter, system-ui, sans-serif";
            ctx.fillText(card.value || "", bx + 14, by + 40);
        });

        y += boxH * 2 + 34;

        const drawSectionTitle = (title) => {
            ctx.fillStyle = "#141414";
            ctx.font = "700 13px Inter, system-ui, sans-serif";
            ctx.fillText(title, padX, y);
            y += 8;
            ctx.strokeStyle = "#EEEEEE";
            ctx.beginPath();
            ctx.moveTo(padX, y);
            ctx.lineTo(width - padX, y);
            ctx.stroke();
            y += 18;
        };

        const drawRightText = (text, x, yPos) => {
            const w = ctx.measureText(text).width;
            ctx.fillText(text, x - w, yPos);
        };

        // 1. One-Off Expenses
        drawSectionTitle("ONE-OFF EXPENSES");
        const expenses = data.expenses || [];
        if (expenses.length === 0) {
            ctx.fillStyle = "#888888";
            ctx.font = "400 12px Inter, system-ui, sans-serif";
            ctx.fillText("No one-off expenses recorded.", padX, y);
            y += 28;
        } else {
            expenses.forEach((exp) => {
                ctx.fillStyle = "#141414";
                ctx.font = "600 12px Inter, system-ui, sans-serif";
                ctx.fillText(exp.description || "", padX, y);

                ctx.font = "700 12px Inter, system-ui, sans-serif";
                drawRightText(exp.amount || "", width - padX, y);

                y += 15;
                ctx.fillStyle = "#666666";
                ctx.font = "400 11px Inter, system-ui, sans-serif";
                ctx.fillText(`Paid by ${exp.paidBy}  •  Split: ${exp.splitMode}`, padX, y);
                y += 19;
            });
        }
        y += 12;

        // 2. Recurring Subscriptions
        drawSectionTitle("RECURRING SUBSCRIPTIONS");
        const subs = data.subscriptions || [];
        if (subs.length === 0) {
            ctx.fillStyle = "#888888";
            ctx.font = "400 12px Inter, system-ui, sans-serif";
            ctx.fillText("No recurring subscriptions recorded.", padX, y);
            y += 28;
        } else {
            subs.forEach((sub) => {
                ctx.fillStyle = "#141414";
                ctx.font = "600 12px Inter, system-ui, sans-serif";
                ctx.fillText(sub.serviceName || "", padX, y);

                ctx.font = "700 12px Inter, system-ui, sans-serif";
                drawRightText(sub.accruedAmount || "", width - padX, y);

                y += 15;
                ctx.fillStyle = "#666666";
                ctx.font = "400 11px Inter, system-ui, sans-serif";
                ctx.fillText(`${sub.cadence}  •  ${sub.cyclesElapsed} cycle(s)  •  Paid by ${sub.paidBy}`, padX, y);
                y += 19;
            });
        }
        y += 12;

        // 3. Member Balances
        drawSectionTitle("MEMBER NET BALANCES");
        const balances = data.balances || [];
        ctx.fillStyle = "#777777";
        ctx.font = "600 11px Inter, system-ui, sans-serif";
        ctx.fillText("Member", padX, y);
        drawRightText("Paid", padX + 340, y);
        drawRightText("Share", padX + 480, y);
        drawRightText("Net", width - padX, y);
        y += 20;

        balances.forEach((row) => {
            ctx.fillStyle = "#141414";
            ctx.font = "600 12px Inter, system-ui, sans-serif";
            ctx.fillText(row.member || "", padX, y);

            ctx.fillStyle = "#444444";
            ctx.font = "400 12px Inter, system-ui, sans-serif";
            drawRightText(row.paid || "", padX + 340, y);
            drawRightText(row.share || "", padX + 480, y);

            ctx.fillStyle = row.net && row.net.startsWith("+")
                ? "#047857"
                : row.net && row.net.startsWith("-")
                    ? "#DC2626"
                    : "#666666";
            ctx.font = "700 12px Inter, system-ui, sans-serif";
            drawRightText(row.net || "", width - padX, y);
            y += 24;
        });
        y += 12;

        // 4. Suggested Transfers
        drawSectionTitle("SUGGESTED TRANSFERS");
        const transfers = data.transfers || [];
        if (transfers.length === 0) {
            ctx.fillStyle = "#047857";
            ctx.font = "600 12px Inter, system-ui, sans-serif";
            ctx.fillText("All settled up!", padX, y);
            y += 24;
        } else {
            transfers.forEach((t) => {
                ctx.fillStyle = "#141414";
                ctx.font = "500 12px Inter, system-ui, sans-serif";
                ctx.fillText(`${t.fromMember}  →  ${t.toMember}`, padX, y);

                ctx.fillStyle = "#6C5CE7";
                ctx.font = "700 12px Inter, system-ui, sans-serif";
                drawRightText(t.amount || "", width - padX, y);
                y += 24;
            });
        }

        // Footer
        ctx.fillStyle = "#999999";
        ctx.font = "400 10px Inter, system-ui, sans-serif";
        ctx.fillText("Generated by SplitTab", padX, h - 18);

        return canvas;
    },

    _triggerDownload: function (url, filename) {
        const a = document.createElement("a");
        a.href = url;
        a.download = filename;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
    },

    downloadReceiptPng: function (data, baseFilename) {
        const canvas = this._renderReceiptCanvas(data);
        const dataUrl = canvas.toDataURL("image/png");
        this._triggerDownload(dataUrl, `${baseFilename || "splittab-receipt"}.png`);
    },

    downloadReceiptPdf: function (data, baseFilename) {
        const canvas = this._renderReceiptCanvas(data);
        const jpegDataUrl = canvas.toDataURL("image/jpeg", 0.95);
        const base64 = jpegDataUrl.split(",")[1];
        const binStr = atob(base64);
        const imgBytes = new Uint8Array(binStr.length);
        for (let i = 0; i < binStr.length; i++) {
            imgBytes[i] = binStr.charCodeAt(i);
        }

        const pageW = 595.28; // A4 width in pt
        const pageH = (canvas.height / canvas.width) * pageW;
        const enc = new TextEncoder();

        const chunks = [];
        const offsets = [];
        let length = 0;

        const pushStr = (str) => {
            const bytes = enc.encode(str);
            chunks.push(bytes);
            length += bytes.length;
        };

        const pushBytes = (bytes) => {
            chunks.push(bytes);
            length += bytes.length;
        };

        pushStr("%PDF-1.4\n");

        // 1: Catalog
        offsets.push(length);
        pushStr("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        // 2: Pages
        offsets.push(length);
        pushStr("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");

        // 3: Page
        offsets.push(length);
        pushStr(`3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ${pageW.toFixed(2)} ${pageH.toFixed(2)}] /Resources << /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>\nendobj\n`);

        // 4: Image XObject
        offsets.push(length);
        pushStr(`4 0 obj\n<< /Type /XObject /Subtype /Image /Width ${canvas.width} /Height ${canvas.height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length ${imgBytes.length} >>\nstream\n`);
        pushBytes(imgBytes);
        pushStr("\nendstream\nendobj\n");

        // 5: Page Content Stream
        const contentStream = `q\n${pageW.toFixed(2)} 0 0 ${pageH.toFixed(2)} 0 0 cm\n/Im0 Do\nQ\n`;
        offsets.push(length);
        pushStr(`5 0 obj\n<< /Length ${contentStream.length} >>\nstream\n${contentStream}endstream\nendobj\n`);

        // xref
        const xrefOffset = length;
        pushStr(`xref\n0 ${offsets.length + 1}\n0000000000 65535 f \n`);
        offsets.forEach((off) => {
            pushStr(`${String(off).padStart(10, "0")} 00000 n \n`);
        });

        pushStr(`trailer\n<< /Size ${offsets.length + 1} /Root 1 0 R >>\nstartxref\n${xrefOffset}\n%%EOF`);

        const pdfBlob = new Blob(chunks, { type: "application/pdf" });
        const blobUrl = URL.createObjectURL(pdfBlob);
        this._triggerDownload(blobUrl, `${baseFilename || "splittab-receipt"}.pdf`);
        setTimeout(() => URL.revokeObjectURL(blobUrl), 5000);
    }
};
