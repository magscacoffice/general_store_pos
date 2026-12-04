import 'package:flutter/material.dart';

import 'db_helper.dart';
import 'sales_screen.dart';

class CustomerHistoryScreen extends StatefulWidget {
  final Map<String, dynamic> customer;
  const CustomerHistoryScreen({super.key, required this.customer});

  @override
  State<CustomerHistoryScreen> createState() => _CustomerHistoryScreenState();
}

class _CustomerHistoryScreenState extends State<CustomerHistoryScreen> {
  List<Map<String, dynamic>> entries = [];
  bool loading = true;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final id = (widget.customer['id'] as num).toInt();
    final rows = await DBHelper.getCustomerHistory(id);
    final parties = await DBHelper.getParties('customer');
    final current = parties.where((p) => (p['id'] as num).toInt() == id);
    if (!mounted) return;
    setState(() {
      entries = rows;
      if (current.isNotEmpty) {
        widget.customer.addAll(current.first);
      }
      loading = false;
    });
  }

  String _date(dynamic value) {
    final parsed = DateTime.tryParse(value?.toString() ?? '');
    if (parsed == null) return value?.toString() ?? '';
    final d = parsed.toLocal();
    return '${d.day.toString().padLeft(2, '0')}-${d.month.toString().padLeft(2, '0')}-${d.year}  ${d.hour.toString().padLeft(2, '0')}:${d.minute.toString().padLeft(2, '0')}';
  }

  Future<void> _manualEntry() async {
    final amount = TextEditingController();
    final note = TextEditingController();
    String entryType = 'manual_debit';
    try {
      final saved = await showDialog<bool>(
        context: context,
        builder: (dialogContext) => StatefulBuilder(
          builder: (dialogContext, setDialogState) => AlertDialog(
            title: const Text('Customer Khata Entry'),
            content: SingleChildScrollView(
              child: Column(mainAxisSize: MainAxisSize.min, children: [
                SegmentedButton<String>(
                  segments: const [
                    ButtonSegment(value: 'manual_debit', label: Text('Debit / Udhaar')),
                    ButtonSegment(value: 'manual_credit', label: Text('Credit / Jama')),
                  ],
                  selected: {entryType},
                  onSelectionChanged: (value) => setDialogState(() => entryType = value.first),
                ),
                const SizedBox(height: 12),
                TextField(
                  controller: amount,
                  autofocus: true,
                  keyboardType: const TextInputType.numberWithOptions(decimal: true),
                  decoration: const InputDecoration(labelText: 'Amount (Rs.)', prefixText: 'Rs. '),
                ),
                const SizedBox(height: 8),
                Wrap(
                  spacing: 5,
                  runSpacing: 5,
                  children: ['7','8','9','4','5','6','1','2','3','0','.','⌫'].map((key) =>
                    SizedBox(width: 54, child: OutlinedButton(
                      onPressed: () {
                        if (key == '⌫') {
                          if (amount.text.isNotEmpty) amount.text = amount.text.substring(0, amount.text.length - 1);
                        } else if (key != '.' || !amount.text.contains('.')) {
                          amount.text += key;
                        }
                        amount.selection = TextSelection.collapsed(offset: amount.text.length);
                        setDialogState(() {});
                      },
                      child: Text(key, style: const TextStyle(fontSize: 18)),
                    )),
                  ).toList(),
                ),
                TextField(controller: note, decoration: const InputDecoration(labelText: 'Note (optional)')),
              ]),
            ),
            actions: [
              TextButton(onPressed: () => Navigator.pop(dialogContext, false), child: const Text('Cancel')),
              FilledButton(onPressed: () => Navigator.pop(dialogContext, true), child: const Text('محفوظ کریں')),
            ],
          ),
        ),
      );
      if (saved != true) return;
      final value = double.tryParse(amount.text.trim());
      if (value == null || !value.isFinite || value <= 0) {
        if (mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Valid amount enter karein.')));
        return;
      }
      await DBHelper.recordKhataManualEntry(
        partyId: (widget.customer['id'] as num).toInt(),
        amount: value,
        entryType: entryType,
        note: note.text.trim(),
      );
      await _load();
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Khata entry saved.')));
    } catch (error) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(error.toString().replaceFirst('Exception: ', ''))));
    } finally {
      amount.dispose();
      note.dispose();
    }
  }

  Future<void> _createBill() async {
    await Navigator.push(
      context,
      MaterialPageRoute(builder: (_) => SalesScreen(initialCustomer: Map<String, dynamic>.from(widget.customer))),
    );
    await _load();
  }

  @override
  Widget build(BuildContext context) {
    final balance = (widget.customer['balance'] as num?)?.toDouble() ?? 0;
    return Scaffold(
      appBar: AppBar(
        title: Text('${widget.customer['name'] ?? 'Customer'} - Khata'),
        backgroundColor: Colors.teal,
        foregroundColor: Colors.white,
      ),
      body: Column(children: [
        Card(
          margin: const EdgeInsets.fromLTRB(12, 12, 12, 8),
          child: ListTile(
            leading: const CircleAvatar(child: Icon(Icons.account_balance_wallet)),
            title: Text(widget.customer['name']?.toString() ?? 'Customer'),
            subtitle: Text('Phone: ${widget.customer['phone'] ?? '—'}'),
            trailing: Column(mainAxisAlignment: MainAxisAlignment.center, crossAxisAlignment: CrossAxisAlignment.end, children: [
              const Text('Net Balance'),
              Text('Rs. ${balance.toStringAsFixed(2)}', style: const TextStyle(fontWeight: FontWeight.bold, color: Colors.teal)),
            ]),
          ),
        ),
        Padding(
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 4),
          child: Row(children: [
            Expanded(child: OutlinedButton.icon(onPressed: _manualEntry, icon: const Icon(Icons.edit_note), label: const Text('Manual Entry'))),
            const SizedBox(width: 8),
            Expanded(child: FilledButton.icon(onPressed: _createBill, icon: const Icon(Icons.add_shopping_cart), label: const Text('ائٹمز شامل کریں'))),
          ]),
        ),
        Expanded(
          child: loading
              ? const Center(child: CircularProgressIndicator())
              : entries.isEmpty
                  ? const Center(child: Text('Is customer ki abhi koi Khata entry nahi hai.'))
                  : RefreshIndicator(
                      onRefresh: _load,
                      child: ListView.separated(
                        padding: const EdgeInsets.fromLTRB(12, 4, 12, 16),
                        itemCount: entries.length,
                        separatorBuilder: (_, _) => const SizedBox(height: 2),
                        itemBuilder: (context, index) {
                          final e = entries[index];
                          final type = e['entry_type']?.toString() ?? '';
                          final amount = (e['amount'] as num?)?.toDouble() ?? 0;
                          final isDebit = type == 'sale' || type == 'manual_debit';
                          final label = switch (type) {
                            'sale' => 'آپ نے ادا کیے • Khata Sale',
                            'receipt' => 'آپ نے وصول کیے • Receipt',
                            'manual_debit' => 'Debit / Udhaar',
                            'manual_credit' => 'Credit / Jama',
                            'return_adjustment' => 'Return Adjustment',
                            _ => type,
                          };
                          return Card(child: ListTile(
                            leading: CircleAvatar(
                              backgroundColor: isDebit ? Colors.red.shade50 : Colors.green.shade50,
                              child: Icon(isDebit ? Icons.call_made : Icons.call_received, color: isDebit ? Colors.red : Colors.green),
                            ),
                            title: Text(e['description']?.toString() ?? label, maxLines: 2, overflow: TextOverflow.ellipsis),
                            subtitle: Text('${_date(e['date'])}\n$label'),
                            isThreeLine: true,
                            trailing: Text('Rs. ${amount.toStringAsFixed(2)}', style: TextStyle(fontWeight: FontWeight.bold, color: isDebit ? Colors.red : Colors.green)),
                          ));
                        },
                      ),
                    ),
        ),
      ]),
    );
  }
}
