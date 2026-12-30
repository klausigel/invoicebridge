// SPDX-License-Identifier: AGPL-3.0-or-later
#if HASSFA
using Kig.InvoiceBridge;

sealed class HassfaProfile : BeosysProfile
{
    public override string DisplayName => "Haßfa";
    public override void VerifyHeader(RgbRaster page) => HassfaPackage.VerifyHeader(page);
}
#endif
