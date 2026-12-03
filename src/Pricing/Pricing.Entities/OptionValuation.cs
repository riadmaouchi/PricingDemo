namespace Pricing.Entities;

public readonly record struct OptionValuation(double TheoreticalValue, double Delta, double Gamma, double Vega, double Theta, double Rho);
