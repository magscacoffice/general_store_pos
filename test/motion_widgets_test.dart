import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:khan_baba_general_store/motion/motion_widgets.dart';

void main() {
  testWidgets('hold-to-confirm cancels early release and executes after full hold', (tester) async {
    var confirmed = 0;
    await tester.pumpWidget(MaterialApp(home: Scaffold(
      body: HoldToConfirmButton(label: 'Delete', onConfirmed: () => confirmed++),
    )));
    final target = find.text('Hold: Delete');
    final early = await tester.startGesture(tester.getCenter(target));
    await tester.pump(const Duration(milliseconds: 350));
    await early.up();
    await tester.pump(const Duration(milliseconds: 300));
    expect(confirmed, 0);

    final full = await tester.startGesture(tester.getCenter(target));
    await tester.pump(const Duration(milliseconds: 1100));
    expect(confirmed, 1);
    await full.up();
    await tester.pump();
  });

  testWidgets('action progress button offers retry after failure', (tester) async {
    var attempts = 0;
    await tester.pumpWidget(MaterialApp(home: Scaffold(
      body: ActionProgressButton(
        label: 'Sync',
        action: () async {
          attempts++;
          if (attempts == 1) throw StateError('offline');
        },
      ),
    )));
    await tester.tap(find.text('Sync'));
    await tester.pump();
    expect(find.text('Retry'), findsOneWidget);
    await tester.tap(find.text('Retry'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 600));
    expect(attempts, 2);
    expect(find.text('Sync'), findsOneWidget);
  });

  testWidgets('search expand reveals input without taking scanner focus until requested', (tester) async {
    await tester.pumpWidget(MaterialApp(home: Scaffold(
      body: SearchExpand(onChanged: (_) {}, onSubmitted: (_) {}),
    )));
    expect(find.byType(TextField), findsNothing);
    await tester.tap(find.byTooltip('Search item'));
    await tester.pumpAndSettle();
    expect(find.byType(TextField), findsOneWidget);
  });
}
