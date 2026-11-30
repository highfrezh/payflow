# E6. Transfer correctness under concurrency

**Question:** when many requests hit PayFlow at the same moment, can a wallet be overspent, can two transfers deadlock, or can a retried request move money twice?

| Part | Status |
|---|---|
| Layer 1: SQL lab (PostgreSQL + `pgbench`) | **Measured** (results below) |
| Layer 2: C# integration stress tests | **Not run yet.** Fill in the results table in section 5 |

> All numbers are results of specific runs on specific machines. The **counts** (how many succeeded, failed or deadlocked) are the findings. The **speed** figures only compare scenarios inside the same run, and will differ on your machine.

## 1. Hypotheses

| # | Hypothesis |
|---|---|
| H1 | Locking both wallets in ascending id order (as `WalletRepository` does) produces **zero deadlocks**, even for opposite transfers between the same two wallets. |
| H2 | A wallet holding enough for N payments can complete **exactly N**, however many requests arrive at once. |
| H3 | When the same Idempotency-Key is sent many times at once, **exactly one** request moves money and the others get the saved result. |
| H4 | A failed transfer leaves **no trace**, including no used-up idempotency key. |
| H5 | After any run, the **ledger reconciles** with the balances: `opening balance + credits - debits = balance`, and every transfer's entries net to zero. |

## 2. Method

**Layer 1: SQL lab.** A small PostgreSQL schema with the same tables and constraints as the EF Core migration, and one function that performs the same steps as `TransferFundsHandler`: claim the key (`INSERT ... ON CONFLICT DO NOTHING`), lock the wallets, read the balances, check funds, write the new balances, record the transfer and two ledger entries, and complete the key. `pgbench` then runs it with 32 clients at once. After each scenario a set of **invariant queries** checks the books.

To show that the safeguards matter, two scenarios deliberately **break** the design (**negative controls**):

- **naive locking:** lock the sender first, then the recipient.
- **no locks:** read and write balances with no explicit locking.

A 2 ms pause is added while locks are held so that races happen reliably instead of rarely. That is part of the method, not the design.

**Layer 2: C# integration tests.** `TransferFundsStressTests` runs the real handler, repositories and unit of work against a real, temporary PostgreSQL database with up to 24 requests in flight, then checks the same invariants.

## 3. How to reproduce

Layer 1 (needs `docker compose up -d`; run from the repo root in Git Bash, WSL, Linux or macOS):

```bash
bash docs/experiments/e6/run-lab.sh
```

Layer 2:

```bash
dotnet test tests/PayFlow.IntegrationTests --filter "FullyQualifiedName~StressTests" --logger "console;verbosity=detailed"
```

## 4. Layer 1 results (measured)

Environment: PostgreSQL 16.15 on Ubuntu 24.04 (a sandbox, not Docker), 32 concurrent clients, default isolation level (Read Committed). Scenario files are in `docs/experiments/e6/`.

| # | Scenario | Requests | Outcomes | Invariants |
|---|---|---:|---|---|
| S1 | **PayFlow approach:** ordered locking, 5 wallets, random transfers (10 s) | 4,605 | 4,605 OK | all pass |
| S2 | **Negative control:** naive locking, 2 wallets, opposite directions (10 s) | 263 | **262 deadlocks**, 1 OK | all pass (deadlocked requests were rolled back) |
| S3 | **PayFlow approach** on the same 2-wallet worst case (10 s) | 3,264 | 3,264 OK, **0 deadlocks** | all pass |
| S4 | **Negative control:** no locks, 2 wallets (10 s) | 287 | 247 OK, 40 deadlocks | **ledger reconciliation FAILED** for both wallets |
| S5 | **Idempotency storm:** 50 distinct keys, requested over and over (5 s) | 17,698 | **50 OK**, 17,648 replays | all pass; 50 transfers and 50 keys stored |
| S6 | **Overspend:** wallet holds exactly 100 payments of NGN 1.00, every client pays NGN 1.00 (5 s) | 2,029 | **exactly 100 OK**, 1,929 insufficient funds | all pass; wallet 1 ended at 0, wallet 2 at 20,000; 100 keys stored |
| S7 | **Negative control:** the same overspend scenario with no locks (5 s) | 3,005 | 2,994 "OK", 11 insufficient funds | **ledger reconciliation FAILED**; 2,994 transfers recorded where only 100 were affordable |

### What the results show

1. **H1 supported.** With ordered locking there were 0 deadlocks in 7,869 requests (S1 and S3), including the worst case of two wallets sending to each other. With the sender-first order, 262 of 263 requests deadlocked in the same situation (S2).
2. **H2 supported.** Exactly 100 payments succeeded out of 2,029 attempts, and the balance ended at exactly 0 (S6).
3. **H3 supported.** Over 17,000 requests across 50 keys produced exactly 50 transfers (S5).
4. **H4 supported.** In S6 only the 100 successful requests left a key behind. The 1,929 rejected ones did not use up their keys.
5. **H5 supported for the PayFlow approach, and informative for the negative controls.**
   - In S7, without locks, the system recorded **2,994 transfers where only 100 were affordable**, yet the balances still looked perfectly healthy (wallet 1 at 0, wallet 2 at 20,000, total conserved, nothing negative). **Only the ledger reconciliation exposed the damage.** This is the strongest argument for keeping a ledger.
   - The `CHECK (balance_kobo >= 0)` constraint **did not fire** in S7: each writer computed a non-negative value from a stale read. The constraint is a last line of defense, **not a substitute for locking**.
   - S4 still shows 40 deadlocks even with "no locks": the `UPDATE` statements themselves take row locks, in different orders for opposite transfers. (S7 had no deadlocks because all its transfers went in the same direction.)

## 5. Layer 2 results (to be filled in after you run the C# tests)

| Scenario | Expected | Result | Requests/s |
|---|---|---|---:|
| Overspend: 100 requests, funds for 10 | exactly 10 succeed, 90 insufficient funds, no other failure, balance 0 | ✅ pass | 157 |
| Busy recipient: 40 senders to one wallet | 40 succeed, recipient +4,000, ledger reconciles | ✅ pass | 69 |
| Ring: A to B to C to A, 90 transfers | all succeed, no deadlock, balances unchanged | ✅ pass | 62 |
| Idempotency storm: 10 keys x 10 repeats | 10 real executions, 90 replays, 10 transfers | ✅ pass | 71 |

Environment: Windows, .NET 10.0.2, PostgreSQL 17 in Docker, up to 24 requests in flight. Date: ______

## 6. Conclusion

Layer 1 supports all five hypotheses for the PayFlow design and shows each safeguard doing real work: ordered locking prevents deadlocks, row locks prevent overspending, the unique key makes duplicates safe, and the ledger catches damage that balances alone hide. **The conclusion for the C# implementation itself is pending Layer 2.**

## 7. Limitations

- Layer 1 models the SQL flow of the handler. It does not execute the C# code, so it cannot catch a bug in the C# or EF Core mapping. That is what Layer 2 is for.
- One database node on one machine. There is no network latency, no replica and no failover.
- Short runs (5 to 10 seconds). A rare race could escape a run this short. A passing result is evidence, not proof. The proof is the reasoning: a fixed lock order cannot form a cycle, and the unique index makes the claim of a key atomic.
- The 2 ms pause in the lab widens race windows on purpose, which makes failures more visible than they would be in production.
- Throughput and latency figures depend on the machine and are not benchmarks of PayFlow.
- Only the Read Committed isolation level was tested.

## 8. Related concepts

- *System Design Interview, Vol. 1*, Chapter 1 (scaling the data tier) and Chapter 7 (unique IDs).
- *Designing Data-Intensive Applications*, the chapter on transactions: lost updates, write skew, deadlocks, and why a unique constraint is the dependable way to prevent duplicates.