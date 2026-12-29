using System;
using Verse;

namespace Helodrace.Economy
{
    // Tunable loan terms, defined once as HD_LoanTerms.
    public sealed class LoanTermsDef : Def
    {
        public int requiredCombinedGoodwill;
        public int baseCredit = 400;
        public float creditPerFinancialGoodwill = 20f;
        public int maximumAmount = 2400;
        public int minimumDays = 1;
        public int maximumDays = 60;
        public float dailyInterest = 0.005f;
        public float overdueDailyInterest = 0.02f;
        public int collectionIntervalDays = 3;
        public int shortfallGoodwillPenalty = 10;
    }

    public static class LoanRules
    {
        public static LoanTermsDef Terms => DefDatabase<LoanTermsDef>.GetNamed("HD_LoanTerms");
        public static float CreditFor(int amount) => amount / 20f;

        // A floor every colony can borrow, widened by positive financial goodwill.
        public static int CreditLimit(LoanTermsDef terms, float financial)
        {
            if (float.IsNaN(financial) || float.IsInfinity(financial)) return 0;
            double limit = terms.baseCredit + Math.Floor(Math.Max(0d, financial) * terms.creditPerFinancialGoodwill + 1e-6);
            return (int)Math.Min(terms.maximumAmount, Math.Max(0d, limit));
        }

        public static bool CanBorrow(LoanTermsDef terms, int diplomatic, float financial, int amount, int days)
            => !float.IsNaN(financial) && !float.IsInfinity(financial)
                && diplomatic + financial >= terms.requiredCombinedGoodwill
                && amount > 0 && amount <= CreditLimit(terms, financial)
                && days >= terms.minimumDays && days <= terms.maximumDays;

        // Interest owed at the due date if nothing is repaid early.
        public static int InterestAtTerm(LoanTermsDef terms, int amount, int days)
            => (int)Math.Ceiling(amount * Rate(terms.dailyInterest) * days - 1e-6);

        // XML rates are floats; read them as the written decimals so 0.005 stays 0.005.
        public static double Rate(float rate) => (double)(decimal)rate;
    }

    // State shared by live contracts and standalone transaction tests. Serialization
    // belongs to LoanContract so the accounting does not depend on game objects.
    // Simple interest accrues on the unpaid principal from delivery, at the normal
    // rate until the due date and at the overdue rate after it.
    public sealed class LoanAccount
    {
        public int ApprovedAmount;
        public int DurationDays;
        public int Disbursed;
        public int Repaid;
        public double Interest;
        public int InterestPaid;
        public int AccruedTick = -1;
        public int FundedTick = -1;
        public bool DeliveryFinished;
        // No interest until the due date; the overdue rate applies after it as usual.
        public bool InterestFree;
        public int Principal => Disbursed - Repaid;
        public int InterestDue => Interest <= 1e-6 ? 0 : (int)Math.Ceiling(Interest - 1e-6);
        public int Owed => Principal + InterestDue;
        public bool Closed => DeliveryFinished && Owed == 0;
        public int Undelivered => ApprovedAmount - Disbursed;
        public int DueTick => FundedTick < 0 ? -1 : FundedTick + DurationDays * 60000;
        public bool Overdue(int now) => DeliveryFinished && Owed > 0 && now >= DueTick;

        public bool TryDisburse(int amount)
        {
            if (DeliveryFinished || amount <= 0 || amount > Undelivered) return false;
            Disbursed += amount;
            return true;
        }

        public void FinishDelivery(int now)
        {
            if (DeliveryFinished) return;
            DeliveryFinished = true;
            if (Disbursed <= 0) return;
            FundedTick = now;
            AccruedTick = now;
        }

        // Interest including what has built up since the last accrual, without storing it.
        public double InterestAt(int now, LoanTermsDef terms)
        {
            if (!DeliveryFinished || Principal <= 0 || AccruedTick < 0 || now <= AccruedTick) return Interest;
            int normalEnd = Math.Min(now, Math.Max(AccruedTick, DueTick));
            int normal = normalEnd - AccruedTick, overdue = now - AccruedTick - normal;
            return Interest + Principal * ((InterestFree ? 0d : LoanRules.Rate(terms.dailyInterest)) * normal + LoanRules.Rate(terms.overdueDailyInterest) * overdue) / 60000d;
        }

        public int OwedAt(int now, LoanTermsDef terms)
        {
            double interest = InterestAt(now, terms);
            return Principal + (interest <= 1e-6 ? 0 : (int)Math.Ceiling(interest - 1e-6));
        }

        public void Accrue(int now, LoanTermsDef terms)
        {
            if (AccruedTick < 0 || now <= AccruedTick) return;
            Interest = InterestAt(now, terms);
            AccruedTick = now;
        }

        // Payments settle interest before principal. Call Accrue first.
        public bool TryRepay(int amount, out int interestPart)
        {
            interestPart = 0;
            if (!DeliveryFinished || amount <= 0 || amount > Owed) return false;
            int due = InterestDue;
            interestPart = Math.Min(amount, due);
            Interest = interestPart == due ? 0d : Interest - interestPart;
            InterestPaid += interestPart;
            Repaid += amount - interestPart;
            return true;
        }
    }
}
